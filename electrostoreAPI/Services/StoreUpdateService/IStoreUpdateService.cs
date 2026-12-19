using ElectrostoreAPI.Dto;

namespace ElectrostoreAPI.Services.StoreUpdateService;

public interface IStoreUpdateService
{
    public Task<ReadStoreUpdateDto> RequestStoreUpdate(int storeId, RequestStoreUpdateDto updateDto, string baseUrl);
}
