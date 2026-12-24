using ElectrostoreAPI.Dto;
using ElectrostoreAPI.Enums;
using ElectrostoreAPI.Models;
using ElectrostoreAPI.Services.FileService;
using ElectrostoreAPI.Services.LedstoreFirmwareService;
using ElectrostoreAPI.Services.SessionService;
using ElectrostoreAPI.Tests.Utils;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Security.Cryptography;
using Xunit;

namespace ElectrostoreAPI.Tests.Services
{
    public class LedstoreFirmwareServiceTests : TestBase
    {
        private readonly Mock<IFileService> _fileService = new();
        private readonly Mock<ISessionService> _sessionService = new();

        public LedstoreFirmwareServiceTests()
        {
            _sessionService.Setup(s => s.GetClientRole()).Returns(UserRole.Admin);
            _fileService
                .Setup(f => f.SaveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<bool>()))
                .ReturnsAsync(new SaveFileResult { path = "ledstoreFirmwares/fw.bin", mime_type = "application/octet-stream" });
        }

        private LedstoreFirmwareService CreateService(ApplicationDbContext context) =>
            new(_mapper, context, _fileService.Object, _sessionService.Object, NullLogger<LedstoreFirmwareService>.Instance);

        private static byte[] BuildImage(byte magic = 0xE9, int length = 64)
        {
            var bytes = new byte[length];
            RandomNumberGenerator.Fill(bytes);
            bytes[0] = magic;
            return bytes;
        }

        private static IFormFile BuildFormFile(byte[] content, string fileName = "firmware.bin")
        {
            var file = new Mock<IFormFile>();
            file.Setup(f => f.FileName).Returns(fileName);
            file.Setup(f => f.Length).Returns(content.Length);
            file.Setup(f => f.OpenReadStream()).Returns(() => new MemoryStream(content));
            return file.Object;
        }

        private static CreateLedstoreFirmwareDto BuildCreateDto(byte[] content, string version = "1.3.0", string platform = "esp32", string? sha256 = null, string fileName = "firmware.bin") => new()
        {
            version_ledstore_firmware = version,
            platform_ledstore_firmware = platform,
            sha256_ledstore_firmware = sha256,
            firmware = BuildFormFile(content, fileName)
        };

        private static string Sha256Hex(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

        private static LedstoreFirmwares BuildFirmware(string version = "1.3.0", string platform = "esp32") => new()
        {
            version_ledstore_firmware = version,
            platform_ledstore_firmware = platform,
            sha256_ledstore_firmware = new string('a', 64),
            size_ledstore_firmware = 64,
            url_ledstore_firmware = "ledstoreFirmwares/fw.bin"
        };

        private static Stores BuildStore(string name = "store") => new()
        {
            name_store = name,
            mqtt_name_store = name + "-mqtt",
            xlength_store = 10,
            ylength_store = 10
        };

        // --- CreateFirmware ---

        [Fact]
        public async Task CreateFirmware_ShouldStoreFileAndComputeSha256()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var content = BuildImage();
            var service = CreateService(context);

            var result = await service.CreateFirmware(BuildCreateDto(content, platform: "ESP32"));

            Assert.Equal("1.3.0", result.version_ledstore_firmware);
            Assert.Equal("esp32", result.platform_ledstore_firmware);
            Assert.Equal(Sha256Hex(content), result.sha256_ledstore_firmware);
            Assert.Equal(content.Length, result.size_ledstore_firmware);
            Assert.Equal(1, await context.LedstoreFirmwares.CountAsync());
        }

        [Fact]
        public async Task CreateFirmware_ShouldAccept_WhenExpectedSha256Matches()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var content = BuildImage();
            var service = CreateService(context);

            var result = await service.CreateFirmware(BuildCreateDto(content, sha256: Sha256Hex(content).ToUpperInvariant()));

            Assert.Equal(Sha256Hex(content), result.sha256_ledstore_firmware);
        }

        [Fact]
        public async Task CreateFirmware_ShouldThrowArgumentException_WhenExpectedSha256DiffersAndNotStore()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);

            await Assert.ThrowsAsync<ArgumentException>(() => service.CreateFirmware(BuildCreateDto(BuildImage(), sha256: new string('0', 64))));

            Assert.Equal(0, await context.LedstoreFirmwares.CountAsync());
            _fileService.Verify(f => f.SaveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task CreateFirmware_ShouldThrowArgumentException_WhenNotAnEspImage()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);

            await Assert.ThrowsAsync<ArgumentException>(() => service.CreateFirmware(BuildCreateDto(BuildImage(magic: 0x00))));
        }

        [Fact]
        public async Task CreateFirmware_ShouldAcceptGzipImage_ForEsp8266()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);
            var image = BuildImage(magic: 0x1F);
            image[1] = 0x8B;

            await service.CreateFirmware(BuildCreateDto(image, platform: "esp8266", fileName: "firmware.bin.gz"));

            Assert.Equal(1, await context.LedstoreFirmwares.CountAsync());
        }

        [Fact]
        public async Task CreateFirmware_ShouldThrowArgumentException_WhenGzipImageForEsp32()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);
            var image = BuildImage(magic: 0x1F);
            image[1] = 0x8B;

            await Assert.ThrowsAsync<ArgumentException>(() => service.CreateFirmware(BuildCreateDto(image, fileName: "firmware.bin.gz")));
        }

        [Fact]
        public async Task CreateFirmware_ShouldThrowArgumentException_WhenNotABinFile()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);

            await Assert.ThrowsAsync<ArgumentException>(() => service.CreateFirmware(BuildCreateDto(BuildImage(), fileName: "firmware.exe")));
        }

        [Fact]
        public async Task CreateFirmware_ShouldThrowArgumentException_WhenUnknownPlatform()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);

            await Assert.ThrowsAsync<ArgumentException>(() => service.CreateFirmware(BuildCreateDto(BuildImage(), platform: "arduino")));
        }

        [Fact]
        public async Task CreateFirmware_ShouldThrowInvalidOperationException_WhenVersionAlreadyExistsForPlatform()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            context.LedstoreFirmwares.Add(BuildFirmware());
            await context.SaveChangesAsync();
            var service = CreateService(context);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateFirmware(BuildCreateDto(BuildImage())));
        }

        [Fact]
        public async Task CreateFirmware_ShouldAllowSameVersionOnAnotherPlatform()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            context.LedstoreFirmwares.Add(BuildFirmware(platform: "esp8266"));
            await context.SaveChangesAsync();
            var service = CreateService(context);

            await service.CreateFirmware(BuildCreateDto(BuildImage(), platform: "esp32"));

            Assert.Equal(2, await context.LedstoreFirmwares.CountAsync());
        }

        [Fact]
        public async Task CreateFirmware_ShouldThrowUnauthorized_WhenNotAdmin()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            _sessionService.Setup(s => s.GetClientRole()).Returns(UserRole.Moderator);
            var service = CreateService(context);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateFirmware(BuildCreateDto(BuildImage())));
        }

        // --- DeleteFirmware ---

        [Fact]
        public async Task DeleteFirmware_ShouldRemoveRowAndFile_AndCancelPendingUpdates()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var firmware = BuildFirmware();
            var store = BuildStore();
            store.ledstore_platform_store = "esp32";
            store.ota_version_store = "1.3.0";
            store.ota_code_hash_store = OtaCode.Hash("code");
            store.ota_expires_at_store = DateTime.UtcNow.AddMinutes(5);
            context.AddRange(firmware, store);
            await context.SaveChangesAsync();
            var service = CreateService(context);

            await service.DeleteFirmware(firmware.id_ledstore_firmware);

            Assert.Equal(0, await context.LedstoreFirmwares.CountAsync());
            _fileService.Verify(f => f.DeleteFile("ledstoreFirmwares/fw.bin"), Times.Once);
            var reloaded = await context.Stores.SingleAsync();
            Assert.Null(reloaded.ota_version_store);
            Assert.Null(reloaded.ota_code_hash_store);
            Assert.Null(reloaded.ota_expires_at_store);
        }

        [Fact]
        public async Task DeleteFirmware_ShouldThrowKeyNotFoundException_WhenMissing()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DeleteFirmware(999));
        }

        // --- DownloadFirmwareForUpdate ---

        private async Task<(LedstoreFirmwareService service, LedstoreFirmwares firmware, Stores store)> ArrangePendingUpdate(
            ApplicationDbContext context, string code = "secret-code", int validForSeconds = 300)
        {
            var firmware = BuildFirmware();
            var store = BuildStore();
            store.ledstore_platform_store = "esp32";
            store.ota_version_store = "1.3.0";
            store.ota_code_hash_store = OtaCode.Hash(code);
            store.ota_expires_at_store = DateTime.UtcNow.AddSeconds(validForSeconds);
            context.AddRange(firmware, store);
            await context.SaveChangesAsync();
            _fileService
                .Setup(f => f.GetFile("ledstoreFirmwares/fw.bin"))
                .ReturnsAsync(() => new GetFileResult { success = true, file_stream = new MemoryStream([0xE9, 1, 2]), mime_type = "application/octet-stream" });
            return (CreateService(context), firmware, store);
        }

        [Fact]
        public async Task DownloadFirmwareForUpdate_ShouldReturnFile_WhenCodeValid()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var (service, firmware, store) = await ArrangePendingUpdate(context);

            var (file, name) = await service.DownloadFirmwareForUpdate(firmware.id_ledstore_firmware, store.id_store, "secret-code");

            Assert.True(file.success);
            Assert.Equal("ledstore-esp32-1.3.0.bin", name);
        }

        [Fact]
        public async Task DownloadFirmwareForUpdate_ShouldThrowKeyNotFound_WhenCodeWrong()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var (service, firmware, store) = await ArrangePendingUpdate(context);

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DownloadFirmwareForUpdate(firmware.id_ledstore_firmware, store.id_store, "wrong"));
        }

        [Fact]
        public async Task DownloadFirmwareForUpdate_ShouldThrowKeyNotFound_WhenCodeEmpty()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var (service, firmware, store) = await ArrangePendingUpdate(context);

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DownloadFirmwareForUpdate(firmware.id_ledstore_firmware, store.id_store, ""));
        }

        [Fact]
        public async Task DownloadFirmwareForUpdate_ShouldThrowKeyNotFound_WhenWindowExpired()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var (service, firmware, store) = await ArrangePendingUpdate(context, validForSeconds: -1);

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DownloadFirmwareForUpdate(firmware.id_ledstore_firmware, store.id_store, "secret-code"));
        }

        [Fact]
        public async Task DownloadFirmwareForUpdate_ShouldThrowKeyNotFound_WhenNoUpdatePending()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var (service, firmware, store) = await ArrangePendingUpdate(context);
            store.ota_code_hash_store = null;
            store.ota_expires_at_store = null;
            store.ota_version_store = null;
            await context.SaveChangesAsync();

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DownloadFirmwareForUpdate(firmware.id_ledstore_firmware, store.id_store, "secret-code"));
        }

        [Fact]
        public async Task DownloadFirmwareForUpdate_ShouldThrowKeyNotFound_WhenCodeUsedForAnotherFirmware()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var (service, _, store) = await ArrangePendingUpdate(context);
            var other = BuildFirmware("9.9.9");
            context.LedstoreFirmwares.Add(other);
            await context.SaveChangesAsync();

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DownloadFirmwareForUpdate(other.id_ledstore_firmware, store.id_store, "secret-code"));
        }

        [Fact]
        public async Task DownloadFirmwareForUpdate_ShouldThrowKeyNotFound_WhenCodeUsedForAnotherStore()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var (service, firmware, _) = await ArrangePendingUpdate(context);
            var otherStore = BuildStore("other");
            context.Stores.Add(otherStore);
            await context.SaveChangesAsync();

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DownloadFirmwareForUpdate(firmware.id_ledstore_firmware, otherStore.id_store, "secret-code"));
        }

        // --- GetFirmwares / DownloadFirmware ---

        [Fact]
        public async Task GetFirmwares_ShouldReturnAllFirmwares()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            context.LedstoreFirmwares.AddRange(BuildFirmware("1.0.0"), BuildFirmware("1.1.0"));
            await context.SaveChangesAsync();
            var service = CreateService(context);

            var result = await service.GetFirmwares();

            Assert.Equal(2, result.pagination.total);
        }

        [Fact]
        public async Task DownloadFirmware_ShouldThrowKeyNotFound_WhenMissing()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DownloadFirmware(999));
        }
    }
}
