using ElectrostoreAPI.Dto;

namespace ElectrostoreAPI.Services.LedstoreFirmwareService;

public interface ILedstoreFirmwareService
{
    public Task<PaginatedResponseDto<ReadLedstoreFirmwareDto>> GetFirmwares(int limit = 100, int offset = 0, List<FilterDto>? rsql = null, SorterDto? sort = null);

    public Task<ReadLedstoreFirmwareDto> GetFirmwareById(int id);

    public Task<ReadLedstoreFirmwareDto> CreateFirmware(CreateLedstoreFirmwareDto firmwareDto);

    public Task DeleteFirmware(int id);

    public Task<(GetFileResult file, string downloadName)> DownloadFirmware(int id);

    public Task<(GetFileResult file, string downloadName)> DownloadFirmwareForUpdate(int idFirmware, int idStore, string code);
}
