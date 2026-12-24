using ElectrostoreWORKER.Extensions;
using ElectrostoreWORKER.Grpc;
using ElectrostoreWORKER.Kafka.Consumers;
using ElectrostoreWORKER.Mqtt;
using ElectrostoreWORKER.Services.ConfigCacheService;
using VaultSharp;
using VaultSharp.V1.AuthMethods.Token;

namespace ElectrostoreWORKER;

public static partial class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        LoadKafkaNativeLibrary();
        ConfigureConfiguration(builder);
        ConfigureVault(builder);
        ConfigureLogging(builder);
        ConfigureGrpcClients(builder);

        AddScopes(builder);

        var app = builder.Build();
        app.Services.GetService<MtlsCertificates>()?.LogStatus(app.Logger);

        MapHealthEndpoint(app);

        app.Run();
    }

    private static void LoadKafkaNativeLibrary()
    {
        // Load the native librdkafka library for Confluent.Kafka on Alpine Linux; not present outside that container (e.g. CI test runs)
        const string alpineLibrdkafkaPath = "/usr/lib/librdkafka.so.1";
        if (File.Exists(alpineLibrdkafkaPath))
        {
            Confluent.Kafka.Library.Load(alpineLibrdkafkaPath);
        }
    }

    private static void ConfigureLogging(WebApplicationBuilder builder)
    {
        builder.Logging.AddSimpleConsole(options =>
        {
            options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
            options.SingleLine = true;
        });
    }

    private static void ConfigureConfiguration(WebApplicationBuilder builder)
    {
        builder.Configuration.AddJsonFile("config/appsettings.json", optional: false, reloadOnChange: true);
        if (builder.Environment.IsDevelopment())
        {
            builder.Configuration.AddJsonFile("config/appsettings.Development.json", optional: true, reloadOnChange: true);
        }
    }

    private static void ConfigureVault(WebApplicationBuilder builder)
    {
        if (!builder.Configuration.GetSection("Vault:Enable").Get<bool>())
        {
            return;
        }

        var authMethod = new TokenAuthMethodInfo(builder.Configuration.GetSection("Vault:Token").Value);
        var vaultConfig = new VaultClientSettings(builder.Configuration.GetSection("Vault:Addr").Value, authMethod);
        builder.Services.AddSingleton<IVaultClient>(new VaultClient(vaultConfig));
        builder.Configuration.AddVaultConfiguration();
    }

    private static void ConfigureGrpcClients(WebApplicationBuilder builder)
    {
        var apiServiceGrpcUrl = builder.Configuration["ApiServiceGrpcUrl"]
            ?? throw new InvalidOperationException("ApiServiceGrpcUrl configuration is missing.");
        // null unless Mtls:Enable: the clients then present this service's certificate and only trust the private CA
        var mtlsCertificates = builder.Configuration.LoadMtlsForGrpcClients(apiServiceGrpcUrl);
        if (mtlsCertificates is not null)
        {
            builder.Services.AddSingleton(mtlsCertificates);
        }

        builder.Services.AddGrpcClient<CommandsGrpc.CommandsGrpcClient>(options =>
        {
            options.Address = new Uri(apiServiceGrpcUrl);
        }).UseMtls(mtlsCertificates);
        builder.Services.AddGrpcClient<ConfigGrpc.ConfigGrpcClient>(options =>
        {
            options.Address = new Uri(apiServiceGrpcUrl);
        }).UseMtls(mtlsCertificates);
        builder.Services.AddGrpcClient<StoresMqttGrpc.StoresMqttGrpcClient>(options =>
        {
            options.Address = new Uri(apiServiceGrpcUrl);
        }).UseMtls(mtlsCertificates);
    }

    private static void AddScopes(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<ConfigCacheService>();
        builder.Services.AddSingleton<IConfigCacheService>(sp => sp.GetRequiredService<ConfigCacheService>());
        builder.Services.AddHostedService(sp => sp.GetRequiredService<ConfigCacheService>());
        builder.Services.AddHostedService<KafkaMqttUserConsumer>();
        builder.Services.AddHostedService<MqttClientService>();
    }

    private static void MapHealthEndpoint(WebApplication app)
    {
        app.MapGet("/health", (IConfigCacheService configCache) =>
            Results.Ok(new
            {
                status = configCache.DemoMode ? "demo" : "healthy"
            }));
    }
}
