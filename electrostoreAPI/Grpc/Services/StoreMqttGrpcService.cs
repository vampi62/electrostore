using ElectrostoreAPI.Dto;
using ElectrostoreAPI.Services.StoreService;
using Grpc.Core;

namespace ElectrostoreAPI.Grpc.Services;

public class StoreMqttGrpcService : StoresMqttGrpc.StoresMqttGrpcBase
{
    private readonly IStoreService _storeService;
    private readonly ILogger<StoreMqttGrpcService> _logger;

    public StoreMqttGrpcService(
        IStoreService storeService,
        ILogger<StoreMqttGrpcService> logger)
    {
        _storeService = storeService;
        _logger = logger;
    }

    public override async Task<UpdateStoreMqttStatusReply> UpdateStoreMqttStatus(
        UpdateStoreMqttStatusRequest request, ServerCallContext context)
    {
        var mqttStatusDto = new UpdateStoreMqttStatusDto
        {
            is_mqtt_connected_store = request.IsMqttConnected,
            ledstore_version_store = request.LedstoreVersion,
            ledstore_platform_store = request.LedstorePlatform
        };
        var updatedCount = await _storeService.UpdateStoreMqttStatusByMqttNameAsync(
            request.MqttNameStore, mqttStatusDto, context.CancellationToken);
        if (updatedCount == 0)
        {
            _logger.LogWarning("UpdateStoreMqttStatus: no store found for MQTT name {MqttName}", request.MqttNameStore);
            return new UpdateStoreMqttStatusReply
            {
                Success = false,
                StoreCount = 0
            };
        }
        _logger.LogInformation("UpdateStoreMqttStatus: {Count} store(s) updated for MQTT name {MqttName} (connected={Connected})",
            updatedCount, request.MqttNameStore, request.IsMqttConnected);
        return new UpdateStoreMqttStatusReply
        {
            Success = true,
            StoreCount = updatedCount
        };
    }
}
