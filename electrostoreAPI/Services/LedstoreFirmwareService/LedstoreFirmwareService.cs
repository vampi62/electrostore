using AutoMapper;
using ElectrostoreAPI.Constants;
using ElectrostoreAPI.Dto;
using ElectrostoreAPI.Enums;
using ElectrostoreAPI.Extensions;
using ElectrostoreAPI.Models;
using ElectrostoreAPI.Services.FileService;
using ElectrostoreAPI.Services.SessionService;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace ElectrostoreAPI.Services.LedstoreFirmwareService;

public class LedstoreFirmwareService : ILedstoreFirmwareService
{
    // First byte of an ESP32 / ESP8266 application image (esp_image_header_t.magic).
    private const byte EspImageMagic = 0xE9;
    // The ESP8266 bootloader also installs a gzipped image, the only kind that fits for an update on a 1 MB flash.
    private const string GzipExtension = ".bin.gz";
    private const string FirmwarePath = "ledstoreFirmwares";
    private const string NotFoundMessage = "Firmware not found";

    private readonly IMapper _mapper;
    private readonly ApplicationDbContext _context;
    private readonly IFileService _fileService;
    private readonly ISessionService _sessionService;
    private readonly ILogger<LedstoreFirmwareService> _logger;

    public LedstoreFirmwareService(IMapper mapper, ApplicationDbContext context, IFileService fileService,
        ISessionService sessionService, ILogger<LedstoreFirmwareService> logger)
    {
        _mapper = mapper;
        _context = context;
        _fileService = fileService;
        _sessionService = sessionService;
        _logger = logger;
    }

    public async Task<PaginatedResponseDto<ReadLedstoreFirmwareDto>> GetFirmwares(int limit = 100, int offset = 0,
        List<FilterDto>? rsql = null, SorterDto? sort = null)
    {
        var query = _context.LedstoreFirmwares.AsQueryable();
        return await query
            .ToPagedQuery(limit, offset, rsql, sort, new SorterDto { field = "id_ledstore_firmware", order = "desc" })
            .ToResponseAsync(firmware => _mapper.Map<List<ReadLedstoreFirmwareDto>>(firmware));
    }

    public async Task<ReadLedstoreFirmwareDto> GetFirmwareById(int id)
    {
        var firmware = await _context.LedstoreFirmwares.FindAsync(id) ?? throw new KeyNotFoundException($"{NotFoundMessage} (id '{id}')");
        return _mapper.Map<ReadLedstoreFirmwareDto>(firmware);
    }

    public async Task<ReadLedstoreFirmwareDto> CreateFirmware(CreateLedstoreFirmwareDto firmwareDto)
    {
        if (_sessionService.GetClientRole() < UserRole.Admin)
        {
            throw new UnauthorizedAccessException("You do not have permission to add a ledstore firmware");
        }
        var platform = firmwareDto.platform_ledstore_firmware.Trim().ToLowerInvariant();
        if (!LedstorePlatforms.All.Contains(platform))
        {
            throw new ArgumentException($"Unknown platform '{firmwareDto.platform_ledstore_firmware}', allowed values are: {string.Join(", ", LedstorePlatforms.All)}");
        }
        var allowGzip = platform == LedstorePlatforms.Esp8266;
        var fileName = firmwareDto.firmware.FileName;
        if (!fileName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)
            && !(allowGzip && fileName.EndsWith(GzipExtension, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("The firmware file must be a .bin file (or .bin.gz for esp8266)");
        }
        var version = firmwareDto.version_ledstore_firmware;
        if (await _context.LedstoreFirmwares.AnyAsync(f => f.version_ledstore_firmware == version && f.platform_ledstore_firmware == platform))
        {
            throw new InvalidOperationException($"Firmware version '{version}' already exists for platform '{platform}'");
        }

        // Buffered (size is capped by the FileSize validation): the whole content is needed for the hash anyway.
        using var content = new MemoryStream();
        await using (var upload = firmwareDto.firmware.OpenReadStream())
        {
            await upload.CopyToAsync(content);
        }
        var bytes = content.ToArray();
        var isGzip = allowGzip && bytes is [0x1F, 0x8B, ..];
        if (!isGzip && (bytes.Length == 0 || bytes[0] != EspImageMagic))
        {
            throw new ArgumentException("The file is not a valid ESP firmware image");
        }
        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (firmwareDto.sha256_ledstore_firmware is not null
            && !string.Equals(firmwareDto.sha256_ledstore_firmware, sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The SHA-256 of the uploaded file does not match the expected one");
        }

        await _fileService.CreateDirectory(FirmwarePath);
        content.Position = 0;
        // Random file name: the file is delivered through the API only (never guessable from the version).
        var extension = isGzip ? GzipExtension : ".bin";
        var savedFile = await _fileService.SaveFile(FirmwarePath, $"ledstore-{platform}-{Guid.NewGuid():N}{extension}",
            "application/octet-stream", content);

        var firmware = new LedstoreFirmwares
        {
            version_ledstore_firmware = version,
            platform_ledstore_firmware = platform,
            sha256_ledstore_firmware = sha256,
            size_ledstore_firmware = bytes.Length,
            url_ledstore_firmware = savedFile.path
        };
        _context.LedstoreFirmwares.Add(firmware);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch
        {
            await _fileService.DeleteFile(savedFile.path);
            throw;
        }
        return _mapper.Map<ReadLedstoreFirmwareDto>(firmware);
    }

    public async Task DeleteFirmware(int id)
    {
        if (_sessionService.GetClientRole() < UserRole.Admin)
        {
            throw new UnauthorizedAccessException("You do not have permission to delete a ledstore firmware");
        }
        var firmware = await _context.LedstoreFirmwares.FindAsync(id) ?? throw new KeyNotFoundException($"{NotFoundMessage} (id '{id}')");

        // A pending update pointing to this firmware can no longer be downloaded: cancel it.
        var pendingStores = await _context.Stores
            .Where(s => s.ota_version_store == firmware.version_ledstore_firmware
                        && s.ledstore_platform_store == firmware.platform_ledstore_firmware)
            .ToListAsync();
        foreach (var store in pendingStores)
        {
            store.ota_version_store = null;
            store.ota_code_hash_store = null;
            store.ota_expires_at_store = null;
        }
        _context.LedstoreFirmwares.Remove(firmware);
        await _context.SaveChangesAsync();
        try
        {
            await _fileService.DeleteFile(firmware.url_ledstore_firmware);
        }
        catch (Exception ex)
        {
            // The database row is gone: an orphan file is harmless, do not fail the request.
            _logger.LogWarning(ex, "Could not delete the firmware file {Path}", firmware.url_ledstore_firmware);
        }
    }

    public async Task<(GetFileResult file, string downloadName)> DownloadFirmware(int id)
    {
        var firmware = await _context.LedstoreFirmwares.FindAsync(id) ?? throw new KeyNotFoundException($"{NotFoundMessage} (id '{id}')");
        return await ReadFile(firmware);
    }

    public async Task<(GetFileResult file, string downloadName)> DownloadFirmwareForUpdate(int idFirmware, int idStore, string code)
    {
        var firmware = await _context.LedstoreFirmwares.FindAsync(idFirmware) ?? throw new KeyNotFoundException(NotFoundMessage);
        var store = await _context.Stores.FindAsync(idStore) ?? throw new KeyNotFoundException(NotFoundMessage);
        if (string.IsNullOrEmpty(code)
            || store.ota_code_hash_store is null
            || store.ota_expires_at_store is null
            || store.ota_expires_at_store < DateTime.UtcNow
            || store.ota_version_store != firmware.version_ledstore_firmware
            || store.ledstore_platform_store != firmware.platform_ledstore_firmware)
        {
            throw new KeyNotFoundException(NotFoundMessage);
        }
        var providedHash = Encoding.ASCII.GetBytes(OtaCode.Hash(code));
        var expectedHash = Encoding.ASCII.GetBytes(store.ota_code_hash_store);
        if (!CryptographicOperations.FixedTimeEquals(providedHash, expectedHash))
        {
            _logger.LogWarning("Invalid firmware download code for store {StoreId}", idStore);
            throw new KeyNotFoundException(NotFoundMessage);
        }
        return await ReadFile(firmware);
    }

    private async Task<(GetFileResult file, string downloadName)> ReadFile(LedstoreFirmwares firmware)
    {
        var result = await _fileService.GetFile(firmware.url_ledstore_firmware);
        if (!result.success || result.file_stream is null)
        {
            throw new KeyNotFoundException(result.error_message ?? NotFoundMessage);
        }
        // SaveFile only keeps the last extension of a gzipped image in the stored path.
        var extension = firmware.url_ledstore_firmware.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? GzipExtension : ".bin";
        return (result, $"ledstore-{firmware.platform_ledstore_firmware}-{firmware.version_ledstore_firmware}{extension}");
    }
}
