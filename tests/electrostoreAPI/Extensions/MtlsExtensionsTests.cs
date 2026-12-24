using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Confluent.Kafka;
using ElectrostoreAPI.Extensions;
using ElectrostoreAPI.Kafka.Producer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace ElectrostoreAPI.Tests.Extensions;

public class MtlsExtensionsTests
{
    private static readonly string[] ServiceNames = ["electrostore-cron", "electrostore-notif", "electrostore-worker"];

    private static IConfiguration BuildConfiguration(Dictionary<string, string?> values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    // ---------- MtlsSettings ----------

    [Fact]
    public void Settings_ShouldBeDisabled_AndAcceptAnyClientOfTheCa_ByDefault()
    {
        var settings = MtlsSettings.FromConfiguration(BuildConfiguration([]));

        Assert.False(settings.Enable);
        Assert.Equal("/app/certs/ca.crt", settings.CaCertPath);
        Assert.Equal("/app/certs/tls.crt", settings.CertPath);
        Assert.Equal("/app/certs/tls.key", settings.KeyPath);
        Assert.Empty(settings.AllowedClientNames);
    }

    [Fact]
    public void Settings_ShouldBindAllowedClientNames()
    {
        var settings = MtlsSettings.FromConfiguration(BuildConfiguration(new Dictionary<string, string?>
        {
            ["Mtls:AllowedClientNames:0"] = "electrostore-cron",
            ["Mtls:AllowedClientNames:1"] = "electrostore-notif",
        }));

        Assert.Equal(["electrostore-cron", "electrostore-notif"], settings.AllowedClientNames);
    }

    // ---------- client certificate validation ----------

    [Fact]
    public void ValidateClientCertificate_ShouldAcceptAnAllowedServiceIssuedByTheCa()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-api"), pki.CaCollection);

        Assert.True(certificates.ValidateClientCertificate(pki.Issue("electrostore-cron"), ServiceNames, NullLogger.Instance));
    }

    [Fact]
    public void ValidateClientCertificate_ShouldMatchAllowedNamesOnTheSubjectAltName()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-api"), pki.CaCollection);
        var cert = pki.Issue("some-generated-name", dnsNames: ["electrostore-worker"]);

        Assert.True(certificates.ValidateClientCertificate(cert, ServiceNames, NullLogger.Instance));
    }

    [Fact]
    public void ValidateClientCertificate_ShouldRejectAServiceThatIsNotAllowed()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-api"), pki.CaCollection);
        var logger = new Mock<ILogger>();

        Assert.False(certificates.ValidateClientCertificate(pki.Issue("electrostore-kafka"), ServiceNames, logger.Object));
        Assert.Contains(logger.Invocations, i => i.Method.Name == nameof(ILogger.Log) && (LogLevel)i.Arguments[0] == LogLevel.Warning);
    }

    [Fact]
    public void ValidateClientCertificate_ShouldAcceptAnyCertificateOfTheCa_WhenNoNameIsConfigured()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-api"), pki.CaCollection);

        Assert.True(certificates.ValidateClientCertificate(pki.Issue("electrostore-kafka"), [], NullLogger.Instance));
    }

    [Fact]
    public void ValidateClientCertificate_ShouldRejectACertificateIssuedByAnotherCa()
    {
        using var pki = new TestPki();
        using var otherPki = new TestPki("Other CA");
        var certificates = new MtlsCertificates(pki.Issue("electrostore-api"), pki.CaCollection);

        Assert.False(certificates.ValidateClientCertificate(otherPki.Issue("electrostore-cron"), ServiceNames, NullLogger.Instance));
    }

    [Fact]
    public void ValidateClientCertificate_ShouldRejectACertificateWithoutClientAuthUsage()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-api"), pki.CaCollection);

        Assert.False(certificates.ValidateClientCertificate(pki.Issue("electrostore-cron", usages: [TestPki.ServerAuth]), ServiceNames, NullLogger.Instance));
    }

    // ---------- AddMtlsGrpcServer ----------

    [Fact]
    public void AddMtlsGrpcServer_ShouldDoNothing_WhenDisabled()
    {
        var builder = WebApplication.CreateBuilder();

        Assert.Null(builder.AddMtlsGrpcServer());
        Assert.DoesNotContain(builder.Services, d => d.ServiceType == typeof(MtlsCertificates));
    }

    [Fact]
    public void AddMtlsGrpcServer_ShouldThrow_WhenTheGrpcEndpointIsNotHttps()
    {
        using var pki = new TestPki();
        var (caCertPath, certPath, keyPath) = pki.WritePemFiles(pki.Issue("electrostore-api"));
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Kestrel:Endpoints:Grpc:Url"] = "http://0.0.0.0:5001",
            ["Mtls:Enable"] = "true",
            ["Mtls:CaCertPath"] = caCertPath,
            ["Mtls:CertPath"] = certPath,
            ["Mtls:KeyPath"] = keyPath,
        });

        var ex = Assert.Throws<InvalidOperationException>(() => builder.AddMtlsGrpcServer());

        Assert.Contains("Kestrel:Endpoints:Grpc:Url", ex.Message);
    }

    // A real Kestrel with the API's endpoint layout: "Grpc" (mTLS once enabled) and "Http" (public REST, unchanged).
    private static async Task<(WebApplication App, string GrpcUrl, string HttpUrl)> StartApiLikeServerAsync(TestPki pki, string[] allowedClientNames)
    {
        var (caCertPath, certPath, keyPath) = pki.WritePemFiles(pki.Issue("electrostore-api", ["electrostoreAPI", "localhost"]));
        var values = new Dictionary<string, string?>
        {
            ["Kestrel:Endpoints:Grpc:Url"] = "https://127.0.0.1:0",
            ["Kestrel:Endpoints:Grpc:Protocols"] = "Http1AndHttp2",
            ["Kestrel:Endpoints:Http:Url"] = "http://127.0.0.1:0",
            ["Kestrel:Endpoints:Http:Protocols"] = "Http1",
            ["Mtls:Enable"] = "true",
            ["Mtls:CaCertPath"] = caCertPath,
            ["Mtls:CertPath"] = certPath,
            ["Mtls:KeyPath"] = keyPath,
        };
        for (var i = 0; i < allowedClientNames.Length; i++)
        {
            values[$"Mtls:AllowedClientNames:{i}"] = allowedClientNames[i];
        }
        // Same builder as the API's Program (CreateSlimBuilder does not load the HTTPS endpoints from configuration)
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(values);
        builder.AddMtlsGrpcServer();
        var app = builder.Build();
        app.MapGet("/", (HttpContext context) => context.Connection.ClientCertificate?.GetNameInfo(X509NameType.SimpleName, false) ?? "anonymous");
        await app.StartAsync();
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
        return (app,
            addresses.Single(a => a.StartsWith("https://")).Replace("127.0.0.1", "localhost"),
            addresses.Single(a => a.StartsWith("http://")));
    }

    private static HttpClient CreateClient(TestPki pki, X509Certificate2? clientCertificate)
    {
        var handler = new SocketsHttpHandler
        {
            SslOptions = new SslClientAuthenticationOptions
            {
                LocalCertificateSelectionCallback = (_, _, _, _, _) => clientCertificate!,
                RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
                    errors == SslPolicyErrors.None
                    || (errors == SslPolicyErrors.RemoteCertificateChainErrors
                        && new MtlsCertificates(pki.Ca, pki.CaCollection).GetValidationError(X509CertificateLoader.LoadCertificate(certificate!.GetRawCertData()), TestPki.ServerAuth) is null),
            },
        };
        if (clientCertificate is null)
        {
            handler.SslOptions.LocalCertificateSelectionCallback = null;
        }
        return new HttpClient(handler);
    }

    [Fact]
    public async Task GrpcEndpoint_ShouldAcceptAnAllowedServiceCertificate()
    {
        using var pki = new TestPki();
        var (app, grpcUrl, _) = await StartApiLikeServerAsync(pki, ServiceNames);
        await using var _ = app;
        using var client = CreateClient(pki, pki.Issue("electrostore-notif"));

        Assert.Equal("electrostore-notif", await client.GetStringAsync(grpcUrl));
    }

    [Fact]
    public async Task GrpcEndpoint_ShouldRefuseAClientWithoutCertificate()
    {
        using var pki = new TestPki();
        var (app, grpcUrl, _) = await StartApiLikeServerAsync(pki, ServiceNames);
        await using var _ = app;
        using var client = CreateClient(pki, null);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(grpcUrl));
    }

    [Fact]
    public async Task GrpcEndpoint_ShouldRefuseACertificateIssuedByAnotherCa()
    {
        using var pki = new TestPki();
        using var otherPki = new TestPki("Other CA");
        var (app, grpcUrl, _) = await StartApiLikeServerAsync(pki, ServiceNames);
        await using var _ = app;
        using var client = CreateClient(pki, otherPki.Issue("electrostore-cron"));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(grpcUrl));
    }

    [Fact]
    public async Task GrpcEndpoint_ShouldRefuseACertificateOfTheCaThatIsNotAllowed()
    {
        using var pki = new TestPki();
        var (app, grpcUrl, _) = await StartApiLikeServerAsync(pki, ServiceNames);
        await using var _ = app;
        using var client = CreateClient(pki, pki.Issue("electrostore-kafka"));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(grpcUrl));
    }

    [Fact]
    public async Task HttpEndpoint_ShouldStayInPlainTextWithoutClientCertificate()
    {
        using var pki = new TestPki();
        var (app, _, httpUrl) = await StartApiLikeServerAsync(pki, ServiceNames);
        await using var _ = app;
        using var client = new HttpClient();

        Assert.Equal("anonymous", await client.GetStringAsync(httpUrl));
    }

    // ---------- Kafka ----------

    [Fact]
    public void WithMtls_ShouldConfigureKafkaSslWithClientCertificate_WhenEnabled()
    {
        var config = new AdminClientConfig { BootstrapServers = "kafka:9092" }.WithMtls(BuildConfiguration(new Dictionary<string, string?>
        {
            ["Mtls:Enable"] = "true",
        }));

        Assert.Equal(SecurityProtocol.Ssl, config.SecurityProtocol);
        Assert.Equal("/app/certs/ca.crt", config.SslCaLocation);
        Assert.Equal("/app/certs/tls.crt", config.SslCertificateLocation);
        Assert.Equal("/app/certs/tls.key", config.SslKeyLocation);
        Assert.Equal(SslEndpointIdentificationAlgorithm.Https, config.SslEndpointIdentificationAlgorithm);
    }

    [Fact]
    public void KafkaProducerService_ShouldLoadThePemCertificateAndKey_WhenMtlsIsEnabled()
    {
        // librdkafka reads ssl.ca.location / ssl.certificate.location / ssl.key.location when the producer is built,
        // so this checks that the PEM files written like generate-mtls-certs.sh does (EC key, PKCS#8) are accepted.
        using var pki = new TestPki();
        var (caCertPath, certPath, keyPath) = pki.WritePemFiles(pki.Issue("electrostore-api"));
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Kafka:BootstrapServers"] = "127.0.0.1:1",
            ["Mtls:Enable"] = "true",
            ["Mtls:CaCertPath"] = caCertPath,
            ["Mtls:CertPath"] = certPath,
            ["Mtls:KeyPath"] = keyPath,
        });

        var exception = Record.Exception(() => new KafkaProducerService(configuration, new Mock<ILogger<KafkaProducerService>>().Object).Dispose());

        Assert.Null(exception);
    }

    [Fact]
    public void KafkaProducerService_ShouldFail_WhenTheMtlsKeyIsMissing()
    {
        using var pki = new TestPki();
        var (caCertPath, certPath, _) = pki.WritePemFiles(pki.Issue("electrostore-api"));
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Kafka:BootstrapServers"] = "127.0.0.1:1",
            ["Mtls:Enable"] = "true",
            ["Mtls:CaCertPath"] = caCertPath,
            ["Mtls:CertPath"] = certPath,
            ["Mtls:KeyPath"] = "/does/not/exist/tls.key",
        });

        Assert.ThrowsAny<Exception>(() => new KafkaProducerService(configuration, new Mock<ILogger<KafkaProducerService>>().Object));
    }
}
