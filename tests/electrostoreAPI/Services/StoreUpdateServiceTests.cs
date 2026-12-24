using ElectrostoreAPI.Dto;
using ElectrostoreAPI.Enums;
using ElectrostoreAPI.Models;
using ElectrostoreAPI.Services.LedstoreFirmwareService;
using ElectrostoreAPI.Services.SessionService;
using ElectrostoreAPI.Services.StoreUpdateService;
using ElectrostoreAPI.Tests.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using MQTTnet;
using MQTTnet.Protocol;
using System.Text.Json;
using Xunit;

namespace ElectrostoreAPI.Tests.Services
{
    public class StoreUpdateServiceTests : TestBase
    {
        private readonly Mock<IMqttClient> _mqttClient = new();
        private readonly Mock<ISessionService> _sessionService = new();
        private readonly List<MqttApplicationMessage> _published = [];

        public StoreUpdateServiceTests()
        {
            _sessionService.Setup(s => s.GetClientRole()).Returns(UserRole.Admin);
            _mqttClient.Setup(c => c.IsConnected).Returns(true);
            _mqttClient
                .Setup(c => c.PublishAsync(It.IsAny<MqttApplicationMessage>(), It.IsAny<CancellationToken>()))
                .Callback<MqttApplicationMessage, CancellationToken>((message, _) => _published.Add(message))
                .ReturnsAsync((MqttClientPublishResult)null!);
        }

        private StoreUpdateService CreateService(ApplicationDbContext context, int? windowSeconds = null)
        {
            var settings = new Dictionary<string, string?>();
            if (windowSeconds is not null) settings["Ledstore:OtaWindowSeconds"] = windowSeconds.ToString();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            return new StoreUpdateService(context, _mqttClient.Object, _sessionService.Object, configuration);
        }

        private static Stores BuildStore(bool connected = true, string? platform = "esp32") => new()
        {
            name_store = "store",
            mqtt_name_store = "store-mqtt",
            xlength_store = 10,
            ylength_store = 10,
            is_mqtt_connected_store = connected,
            ledstore_platform_store = platform,
            ledstore_version_store = "1.2.0"
        };

        private static LedstoreFirmwares BuildFirmware(string version = "1.3.0", string platform = "esp32") => new()
        {
            version_ledstore_firmware = version,
            platform_ledstore_firmware = platform,
            sha256_ledstore_firmware = new string('b', 64),
            size_ledstore_firmware = 1234,
            url_ledstore_firmware = "ledstoreFirmwares/fw.bin"
        };

        private static RequestStoreUpdateDto Request(string version = "1.3.0") => new() { version = version };

        [Fact]
        public async Task RequestStoreUpdate_ShouldPublishCommandWithDownloadUrl()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore();
            var firmware = BuildFirmware();
            context.AddRange(store, firmware);
            await context.SaveChangesAsync();
            var service = CreateService(context);

            var result = await service.RequestStoreUpdate(store.id_store, Request(), "https://api.example.com/");

            var message = Assert.Single(_published);
            Assert.Equal("electrostore/store-mqtt/update", message.Topic);
            Assert.Equal(MqttQualityOfServiceLevel.AtLeastOnce, message.QualityOfServiceLevel);
            Assert.False(message.Retain);
            using var payload = JsonDocument.Parse(message.ConvertPayloadToString());
            Assert.Equal("1.3.0", payload.RootElement.GetProperty("version").GetString());
            Assert.Equal(new string('b', 64), payload.RootElement.GetProperty("sha256").GetString());
            Assert.Equal(1234, payload.RootElement.GetProperty("size").GetInt64());
            var url = payload.RootElement.GetProperty("url").GetString()!;
            Assert.StartsWith($"https://api.example.com/api/ledstore/firmware/{firmware.id_ledstore_firmware}/ota?store={store.id_store}&code=", url);
            Assert.Equal("1.3.0", result.version);
            Assert.Equal("esp32", result.platform);
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldStoreOnlyTheHashOfTheCode()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore();
            context.AddRange(store, BuildFirmware());
            await context.SaveChangesAsync();
            var service = CreateService(context, windowSeconds: 120);

            var before = DateTime.UtcNow;
            var result = await service.RequestStoreUpdate(store.id_store, Request(), "https://api.example.com");

            using var payload = JsonDocument.Parse(_published[0].ConvertPayloadToString());
            var code = payload.RootElement.GetProperty("url").GetString()!.Split("code=")[1];
            var reloaded = await context.Stores.SingleAsync();
            Assert.Equal("1.3.0", reloaded.ota_version_store);
            Assert.Equal(OtaCode.Hash(code), reloaded.ota_code_hash_store);
            Assert.NotEqual(code, reloaded.ota_code_hash_store);
            Assert.InRange(reloaded.ota_expires_at_store!.Value, before.AddSeconds(119), before.AddSeconds(125));
            Assert.Equal(reloaded.ota_expires_at_store, result.expires_at);
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldIssueDifferentCodesEachTime()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore();
            context.AddRange(store, BuildFirmware());
            await context.SaveChangesAsync();
            var service = CreateService(context);

            await service.RequestStoreUpdate(store.id_store, Request(), "https://a");
            await service.RequestStoreUpdate(store.id_store, Request(), "https://a");

            Assert.Equal(2, _published.Count);
            Assert.NotEqual(_published[0].ConvertPayloadToString(), _published[1].ConvertPayloadToString());
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldClampWindowToConfiguredBounds()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore();
            context.AddRange(store, BuildFirmware());
            await context.SaveChangesAsync();
            var service = CreateService(context, windowSeconds: 999999);

            var before = DateTime.UtcNow;
            await service.RequestStoreUpdate(store.id_store, Request(), "https://a");

            var expires = (await context.Stores.SingleAsync()).ota_expires_at_store!.Value;
            Assert.True(expires <= before.AddSeconds(3601));
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldThrowKeyNotFound_WhenStoreMissing()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var service = CreateService(context);

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.RequestStoreUpdate(999, Request(), "https://a"));
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldThrowKeyNotFound_WhenFirmwareMissingForPlatform()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore(platform: "esp32");
            context.AddRange(store, BuildFirmware(platform: "esp8266"));
            await context.SaveChangesAsync();
            var service = CreateService(context);

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.RequestStoreUpdate(store.id_store, Request(), "https://a"));
            Assert.Empty(_published);
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldThrowInvalidOperation_WhenStoreOffline()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore(connected: false);
            context.AddRange(store, BuildFirmware());
            await context.SaveChangesAsync();
            var service = CreateService(context);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.RequestStoreUpdate(store.id_store, Request(), "https://a"));
            Assert.Empty(_published);
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldThrowInvalidOperation_WhenPlatformUnknown()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore(platform: null);
            context.AddRange(store, BuildFirmware());
            await context.SaveChangesAsync();
            var service = CreateService(context);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.RequestStoreUpdate(store.id_store, Request(), "https://a"));
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldThrowUnauthorized_WhenNotAdmin()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            _sessionService.Setup(s => s.GetClientRole()).Returns(UserRole.User);
            var service = CreateService(context);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RequestStoreUpdate(1, Request(), "https://a"));
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldThrowNotImplemented_WhenMqttDisconnected()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore();
            context.AddRange(store, BuildFirmware());
            await context.SaveChangesAsync();
            _mqttClient.Setup(c => c.IsConnected).Returns(false);
            var service = CreateService(context);

            await Assert.ThrowsAsync<NotImplementedException>(() => service.RequestStoreUpdate(store.id_store, Request(), "https://a"));
            Assert.Null((await context.Stores.SingleAsync()).ota_code_hash_store);
        }

        [Fact]
        public async Task RequestStoreUpdate_ShouldRevokeCode_WhenPublishFails()
        {
            using var context = new ApplicationDbContext(_dbContextOptions);
            var store = BuildStore();
            context.AddRange(store, BuildFirmware());
            await context.SaveChangesAsync();
            _mqttClient
                .Setup(c => c.PublishAsync(It.IsAny<MqttApplicationMessage>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("broker down"));
            var service = CreateService(context);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.RequestStoreUpdate(store.id_store, Request(), "https://a"));

            var reloaded = await context.Stores.SingleAsync();
            Assert.Null(reloaded.ota_code_hash_store);
            Assert.Null(reloaded.ota_version_store);
            Assert.Null(reloaded.ota_expires_at_store);
        }
    }
}
