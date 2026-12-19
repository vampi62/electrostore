using ElectrostoreWORKER.Grpc;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;
using System.Text.Json;

namespace ElectrostoreWORKER.Mqtt;

public class MqttClientService : BackgroundService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<MqttClientService> _logger;
    private readonly StoresMqttGrpc.StoresMqttGrpcClient _grpcClient;

    public MqttClientService(
        IConfiguration configuration,
        ILogger<MqttClientService> logger,
        StoresMqttGrpc.StoresMqttGrpcClient grpcClient)
    {
        _configuration = configuration;
        _logger        = logger;
        _grpcClient    = grpcClient;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var host = _configuration["Mqtt:Host"] ?? "mosquitto";
        var portStr = _configuration["Mqtt:Port"] ?? "1883";
        var username = _configuration["Mqtt:Username"] ?? string.Empty;
        var password = _configuration["Mqtt:Password"] ?? string.Empty;
        var clientId = _configuration["Mqtt:ClientId"] ?? $"worker-{Guid.NewGuid():N}";

        if (!int.TryParse(portStr, out var port)) port = 1883;

        using var client = CreateMqttClient();

        client.ApplicationMessageReceivedAsync += OnMessageReceivedAsync;

        var optionsBuilder = new MqttClientOptionsBuilder()
            .WithTcpServer(host, port)
            .WithClientId(clientId)
            .WithCleanSession();

        if (!string.IsNullOrWhiteSpace(username))
            optionsBuilder = optionsBuilder.WithCredentials(username, password);

        // Optional: TLS is only needed when the broker is reached through an untrusted network
        // (e.g. behind a Traefik TCP/TLS router). The server certificate is validated against the system store.
        if (_configuration.GetValue<bool>("Mqtt:Tls"))
            optionsBuilder = optionsBuilder.WithTlsOptions(o => o.UseTls());

        var options = optionsBuilder.Build();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogInformation("MQTT: connecting to {Host}:{Port}...", host, port);
                await client.ConnectAsync(options, stoppingToken);

                var subscribeOptions = new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter("electrostore/+/status", MqttQualityOfServiceLevel.AtLeastOnce)
                    .Build();

                await client.SubscribeAsync(subscribeOptions, stoppingToken);
                _logger.LogInformation("MQTT: connected and subscribed.");

                // Wait until disconnected or stopped
                while (client.IsConnected && !stoppingToken.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "MQTT: connection error. Retrying in 10 s.");
            }

            if (!stoppingToken.IsCancellationRequested)
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }

        if (client.IsConnected)
            await client.DisconnectAsync(cancellationToken: stoppingToken);
    }

    // Virtual so unit tests can substitute a mocked IMqttClient instead of a real network connection.
    protected virtual IMqttClient CreateMqttClient() => new MqttClientFactory().CreateMqttClient();

    private Task OnMessageReceivedAsync(MqttApplicationMessageReceivedEventArgs e)
    {
        var topic   = e.ApplicationMessage.Topic;
        var payload = e.ApplicationMessage.ConvertPayloadToString();

        _logger.LogDebug("MQTT received - topic={Topic}, payload={Payload}", topic, payload);

        // Expected format: electrostore/{mqtt_name_store}/status
        const string prefix = "electrostore/";
        const string suffix = "/status";

        if (topic.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && topic.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            var mqttName = topic[prefix.Length..^suffix.Length];

            if (!string.IsNullOrWhiteSpace(mqttName))
            {
                var status = ParseStatusPayload(payload);
                _ = UpdateStoreMqttStatusAsync(mqttName, status.IsConnected, status.Version, status.Platform);
            }
        }

        return Task.CompletedTask;
    }

    internal readonly record struct StoreStatus(bool IsConnected, string Version, string Platform);

    /// <summary>
    /// Status published by a ledstore: either the plain string "online"/"offline" (older firmware, and the Last Will),
    /// or JSON <c>{"status":"online","version":"1.3.0","platform":"esp32"}</c>.
    /// </summary>
    internal static StoreStatus ParseStatusPayload(string? payload)
    {
        var text = payload?.Trim() ?? string.Empty;
        if (text.StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                var statusText = GetString(root, "status");
                return new StoreStatus(
                    statusText is "1" or "true" or "online",
                    GetString(root, "version"),
                    GetString(root, "platform"));
            }
            catch (JsonException)
            {
                return new StoreStatus(false, string.Empty, string.Empty);
            }
        }
        return new StoreStatus(text is "1" or "true" or "online", string.Empty, string.Empty);
    }

    private static string GetString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? string.Empty
            : string.Empty;

    private async Task UpdateStoreMqttStatusAsync(string mqttNameStore, bool isConnected, string version, string platform)
    {
        try
        {
            var reply = await _grpcClient.UpdateStoreMqttStatusAsync(
                new UpdateStoreMqttStatusRequest
                {
                    MqttNameStore   = mqttNameStore,
                    IsMqttConnected = isConnected,
                    LedstoreVersion = version,
                    LedstorePlatform = platform
                });

            if (reply.Success)
                _logger.LogInformation(
                    "MQTT: store(s) '{Name}' updated - connected={Connected}, version={Version}, count={Count}",
                    mqttNameStore, isConnected, version, reply.StoreCount);
            else
                _logger.LogWarning(
                    "MQTT: no store found for mqtt_name_store='{Name}'.", mqttNameStore);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MQTT: gRPC error in UpdateStoreMqttStatus (name={Name}).", mqttNameStore);
        }
    }
}