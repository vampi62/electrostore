using ElectrostoreAPI.Constants;
using ElectrostoreAPI.Dto;
using ElectrostoreAPI.Enums;
using ElectrostoreAPI.Services.LedstoreFirmwareService;
using ElectrostoreAPI.Services.SessionService;
using Microsoft.EntityFrameworkCore;
using MQTTnet;
using MQTTnet.Protocol;
using System.Text.Json;

namespace ElectrostoreAPI.Services.StoreUpdateService;

public class StoreUpdateService : IStoreUpdateService
{
    public const string UpdateTopicSuffix = "update";
    private const int DefaultWindowSeconds = 600;
    private const int MinWindowSeconds = 30;
    private const int MaxWindowSeconds = 3600;

    private readonly ApplicationDbContext _context;
    private readonly IMqttClient _mqttClient;
    private readonly ISessionService _sessionService;
    private readonly int _windowSeconds;

    public StoreUpdateService(ApplicationDbContext context, IMqttClient mqttClient, ISessionService sessionService, IConfiguration configuration)
    {
        _context = context;
        _mqttClient = mqttClient;
        _sessionService = sessionService;
        _windowSeconds = Math.Clamp(configuration.GetValue("Ledstore:OtaWindowSeconds", DefaultWindowSeconds), MinWindowSeconds, MaxWindowSeconds);
    }

    public async Task<ReadStoreUpdateDto> RequestStoreUpdate(int storeId, RequestStoreUpdateDto updateDto, string baseUrl)
    {
        if (_sessionService.GetClientRole() < UserRole.Admin)
        {
            throw new UnauthorizedAccessException("You do not have permission to update a store");
        }
        var store = await _context.Stores.FindAsync(storeId) ?? throw new KeyNotFoundException($"Store with id '{storeId}' not found");
        if (!store.is_mqtt_connected_store)
        {
            throw new InvalidOperationException("The store is not connected to MQTT");
        }
        if (string.IsNullOrEmpty(store.ledstore_platform_store))
        {
            throw new InvalidOperationException("The platform of the store is unknown: its firmware does not report it, it must be flashed manually once");
        }
        var firmware = await _context.LedstoreFirmwares.FirstOrDefaultAsync(f =>
                f.version_ledstore_firmware == updateDto.version && f.platform_ledstore_firmware == store.ledstore_platform_store)
            ?? throw new KeyNotFoundException($"Firmware version '{updateDto.version}' not found for platform '{store.ledstore_platform_store}'");
        if (!_mqttClient.IsConnected)
        {
            throw new NotImplementedException("MQTT client is not connected");
        }

        // One-time secret carried by the download URL; only its hash is kept in the database.
        var code = OtaCode.Generate();
        var expiresAt = DateTime.UtcNow.AddSeconds(_windowSeconds);
        store.ota_version_store = firmware.version_ledstore_firmware;
        store.ota_code_hash_store = OtaCode.Hash(code);
        store.ota_expires_at_store = expiresAt;
        await _context.SaveChangesAsync();

        var url = $"{baseUrl.TrimEnd('/')}/api/ledstore/firmware/{firmware.id_ledstore_firmware}/ota?store={store.id_store}&code={code}";
        var message = new MqttApplicationMessageBuilder()
            .WithTopic($"electrostore/{store.mqtt_name_store}/{UpdateTopicSuffix}")
            .WithPayload(JsonSerializer.Serialize(new
            {
                version = firmware.version_ledstore_firmware,
                sha256 = firmware.sha256_ledstore_firmware,
                size = firmware.size_ledstore_firmware,
                url,
                expires_at = expiresAt
            }))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(false) // a stale command must never be replayed to a store that reconnects later
            .Build();
        try
        {
            await _mqttClient.PublishAsync(message);
        }
        catch
        {
            // Nothing was delivered: do not leave a valid code behind.
            store.ota_version_store = null;
            store.ota_code_hash_store = null;
            store.ota_expires_at_store = null;
            await _context.SaveChangesAsync();
            throw;
        }
        return new ReadStoreUpdateDto
        {
            id_store = store.id_store,
            version = firmware.version_ledstore_firmware,
            platform = firmware.platform_ledstore_firmware,
            expires_at = expiresAt
        };
    }
}
