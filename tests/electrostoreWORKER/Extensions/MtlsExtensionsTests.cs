using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Confluent.Kafka;
using ElectrostoreWORKER.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ElectrostoreWORKER.Tests.Extensions;

public class MtlsExtensionsTests
{
    private static IConfiguration BuildConfiguration(Dictionary<string, string?> values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static Dictionary<string, string?> MtlsValues((string CaCertPath, string CertPath, string KeyPath) files)
    {
        return new Dictionary<string, string?>
        {
            ["Mtls:Enable"] = "true",
            ["Mtls:CaCertPath"] = files.CaCertPath,
            ["Mtls:CertPath"] = files.CertPath,
            ["Mtls:KeyPath"] = files.KeyPath,
        };
    }

    // ---------- MtlsSettings ----------

    [Fact]
    public void Settings_ShouldBeDisabled_WithKubernetesStylePaths_ByDefault()
    {
        var settings = MtlsSettings.FromConfiguration(BuildConfiguration([]));

        Assert.False(settings.Enable);
        Assert.Equal("/app/certs/ca.crt", settings.CaCertPath);
        Assert.Equal("/app/certs/tls.crt", settings.CertPath);
        Assert.Equal("/app/certs/tls.key", settings.KeyPath);
    }

    // ---------- Kafka ----------

    [Fact]
    public void WithMtls_ShouldLeaveKafkaConfigUntouched_WhenDisabled()
    {
        var config = new ProducerConfig { BootstrapServers = "kafka:9092" }.WithMtls(BuildConfiguration([]));

        Assert.Null(config.SecurityProtocol);
        Assert.Null(config.SslCertificateLocation);
    }

    [Fact]
    public void WithMtls_ShouldConfigureKafkaSslWithClientCertificate_WhenEnabled()
    {
        var config = new ConsumerConfig { BootstrapServers = "kafka:9092" }.WithMtls(BuildConfiguration(new Dictionary<string, string?>
        {
            ["Mtls:Enable"] = "true",
            ["Mtls:CaCertPath"] = "/certs/ca.crt",
            ["Mtls:CertPath"] = "/certs/tls.crt",
            ["Mtls:KeyPath"] = "/certs/tls.key",
        }));

        Assert.Equal(SecurityProtocol.Ssl, config.SecurityProtocol);
        Assert.Equal("/certs/ca.crt", config.SslCaLocation);
        Assert.Equal("/certs/tls.crt", config.SslCertificateLocation);
        Assert.Equal("/certs/tls.key", config.SslKeyLocation);
        Assert.Equal(SslEndpointIdentificationAlgorithm.Https, config.SslEndpointIdentificationAlgorithm);
    }

    // ---------- LoadMtlsForGrpcClients ----------

    [Fact]
    public void LoadMtlsForGrpcClients_ShouldReturnNull_WhenDisabled()
    {
        Assert.Null(BuildConfiguration([]).LoadMtlsForGrpcClients("http://electrostoreAPI:5001"));
    }

    [Fact]
    public void LoadMtlsForGrpcClients_ShouldThrow_WhenGrpcUrlIsNotHttps()
    {
        using var pki = new TestPki();
        var configuration = BuildConfiguration(MtlsValues(pki.WritePemFiles(pki.Issue("electrostore-worker"))));

        var ex = Assert.Throws<InvalidOperationException>(() => configuration.LoadMtlsForGrpcClients("http://electrostoreAPI:5001"));

        Assert.Contains("ApiServiceGrpcUrl", ex.Message);
    }

    [Fact]
    public void LoadMtlsForGrpcClients_ShouldThrowNamingTheSetting_WhenAFileIsMissing()
    {
        using var pki = new TestPki();
        var values = MtlsValues(pki.WritePemFiles(pki.Issue("electrostore-worker")));
        values["Mtls:KeyPath"] = "/does/not/exist/tls.key";

        var ex = Assert.Throws<InvalidOperationException>(() => BuildConfiguration(values).LoadMtlsForGrpcClients("https://electrostoreAPI:5001"));

        Assert.Contains("Mtls:KeyPath", ex.Message);
    }

    [Fact]
    public void LoadMtlsForGrpcClients_ShouldLoadTheCertificateAndTheCa_FromPemFiles()
    {
        using var pki = new TestPki();
        var configuration = BuildConfiguration(MtlsValues(pki.WritePemFiles(pki.Issue("electrostore-worker"))));

        var certificates = configuration.LoadMtlsForGrpcClients("https://electrostoreAPI:5001");

        Assert.NotNull(certificates);
        Assert.True(certificates.Certificate.HasPrivateKey);
        Assert.Equal("CN=electrostore-worker", certificates.Certificate.Subject);
        Assert.Equal(pki.Ca.Thumbprint, Assert.Single(certificates.TrustedCas).Thumbprint);
    }

    // ---------- certificate validation ----------

    [Fact]
    public void GetValidationError_ShouldAcceptACertificateIssuedByTheCa()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);

        Assert.Null(certificates.GetValidationError(pki.Issue("electrostore-api"), TestPki.ServerAuth));
    }

    [Fact]
    public void GetValidationError_ShouldRejectACertificateIssuedByAnotherCa()
    {
        using var pki = new TestPki();
        using var otherPki = new TestPki("Other CA");
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);

        Assert.NotNull(certificates.GetValidationError(otherPki.Issue("electrostore-api"), TestPki.ServerAuth));
    }

    [Fact]
    public void GetValidationError_ShouldRejectAnExpiredCertificate()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);
        var expired = pki.Issue("electrostore-api", notBefore: DateTimeOffset.UtcNow.AddDays(-10), notAfter: DateTimeOffset.UtcNow.AddDays(-1));

        Assert.NotNull(certificates.GetValidationError(expired, TestPki.ServerAuth));
    }

    [Fact]
    public void GetValidationError_ShouldRejectACertificateWithoutTheRequiredUsage()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);
        var clientOnly = pki.Issue("electrostore-api", usages: [TestPki.ClientAuth]);

        Assert.NotNull(certificates.GetValidationError(clientOnly, TestPki.ServerAuth));
    }

    [Fact]
    public void ValidateServerCertificate_ShouldReject_WhenTheHostNameDoesNotMatch()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);

        Assert.False(certificates.ValidateServerCertificate(pki.Issue("electrostore-api"), SslPolicyErrors.RemoteCertificateNameMismatch, NullLogger.Instance));
        Assert.False(certificates.ValidateServerCertificate(null, SslPolicyErrors.RemoteCertificateNotAvailable, NullLogger.Instance));
    }

    [Fact]
    public void ValidateServerCertificate_ShouldIgnoreTheSystemStoreChainError_WhenIssuedByThePrivateCa()
    {
        using var pki = new TestPki();
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);

        Assert.True(certificates.ValidateServerCertificate(pki.Issue("electrostore-api"), SslPolicyErrors.RemoteCertificateChainErrors, NullLogger.Instance));
    }

    // ---------- gRPC client handler, against a real TLS server ----------

    private static async Task<(WebApplication App, string Url)> StartServerAsync(X509Certificate2 serverCertificate)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(https =>
        {
            https.ServerCertificate = serverCertificate;
            https.ClientCertificateMode = ClientCertificateMode.RequireCertificate;
            // the test server accepts any client certificate and echoes its common name
            https.ClientCertificateValidation = (_, _, _) => true;
        })));
        var app = builder.Build();
        app.MapGet("/", (HttpContext context) => context.Connection.ClientCertificate?.GetNameInfo(X509NameType.SimpleName, false) ?? "none");
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return (app, address.Replace("127.0.0.1", "localhost"));
    }

    [Fact]
    public async Task GrpcClientHandler_ShouldPresentTheServiceCertificate_ToAServerIssuedByTheCa()
    {
        using var pki = new TestPki();
        var (app, url) = await StartServerAsync(pki.Issue("electrostore-api", ["localhost"]));
        await using var _ = app;
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);
        using var client = new HttpClient(certificates.CreateGrpcClientHandler(NullLogger.Instance));

        Assert.Equal("electrostore-worker", await client.GetStringAsync(url));
    }

    [Fact]
    public async Task GrpcClientHandler_ShouldRefuseAServerIssuedByAnotherCa()
    {
        using var pki = new TestPki();
        using var otherPki = new TestPki("Other CA");
        var (app, url) = await StartServerAsync(otherPki.Issue("electrostore-api", ["localhost"]));
        await using var _ = app;
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);
        using var client = new HttpClient(certificates.CreateGrpcClientHandler(NullLogger.Instance));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(url));
    }

    [Fact]
    public async Task GrpcClientHandler_ShouldRefuseAServerWhoseCertificateIsForAnotherHost()
    {
        using var pki = new TestPki();
        var (app, url) = await StartServerAsync(pki.Issue("electrostore-kafka", ["kafka"]));
        await using var _ = app;
        var certificates = new MtlsCertificates(pki.Issue("electrostore-worker"), pki.CaCollection);
        using var client = new HttpClient(certificates.CreateGrpcClientHandler(NullLogger.Instance));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(url));
    }
}
