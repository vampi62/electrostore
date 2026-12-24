using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Confluent.Kafka;

namespace ElectrostoreWORKER.Extensions;

// Optional mutual TLS between the internal services: the gRPC calls to electrostoreAPI and the Kafka connections.
// Off by default: when the whole stack runs on a single Docker network the traffic never leaves the host.
// The certificates are plain PEM files (ca.crt, tls.crt, tls.key: the layout of a Kubernetes TLS secret),
// so they can come from the generator's script, cert-manager, Vault PKI... and be mounted by any container runtime.
public sealed class MtlsSettings
{
    public const string SectionName = "Mtls";

    public bool Enable { get; init; }
    // CA bundle (one or more PEM certificates) the peers' certificates must be issued by.
    public string CaCertPath { get; init; } = "/app/certs/ca.crt";
    // Certificate and private key (PEM) presented by this service.
    public string CertPath { get; init; } = "/app/certs/tls.crt";
    public string KeyPath { get; init; } = "/app/certs/tls.key";

    public static MtlsSettings FromConfiguration(IConfiguration configuration)
    {
        return configuration.GetSection(SectionName).Get<MtlsSettings>() ?? new MtlsSettings();
    }
}

public sealed class MtlsCertificates
{
    private static readonly Oid ServerAuthentication = new("1.3.6.1.5.5.7.3.1");

    public X509Certificate2 Certificate { get; }
    public X509Certificate2Collection TrustedCas { get; }

    public MtlsCertificates(X509Certificate2 certificate, X509Certificate2Collection trustedCas)
    {
        Certificate = certificate;
        TrustedCas = trustedCas;
    }

    public static MtlsCertificates Load(MtlsSettings settings)
    {
        EnsureFileExists("Mtls:CaCertPath", settings.CaCertPath);
        EnsureFileExists("Mtls:CertPath", settings.CertPath);
        EnsureFileExists("Mtls:KeyPath", settings.KeyPath);

        var trustedCas = new X509Certificate2Collection();
        trustedCas.ImportFromPemFile(settings.CaCertPath);
        if (trustedCas.Count == 0)
        {
            throw new InvalidOperationException($"Mtls:CaCertPath ('{settings.CaCertPath}') does not contain any PEM certificate.");
        }

        var certificate = X509Certificate2.CreateFromPemFile(settings.CertPath, settings.KeyPath);
        if (OperatingSystem.IsWindows())
        {
            // SslStream on Windows cannot use a private key that only lives in memory (local runs outside a container)
            using var ephemeral = certificate;
            certificate = X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pkcs12), null);
        }
        return new MtlsCertificates(certificate, trustedCas);
    }

    // Returns null when the peer certificate was issued by one of the trusted CAs, is currently valid and allows
    // the required usage (server or client authentication); otherwise the reason it is rejected.
    public string? GetValidationError(X509Certificate2 peer, Oid requiredUsage)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.AddRange(TrustedCas);
        // Private CA without CRL / OCSP responder
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.ApplicationPolicy.Add(requiredUsage);
        if (chain.Build(peer))
        {
            return null;
        }
        var reasons = chain.ChainStatus
            .Select(status => status.StatusInformation.Trim())
            .Where(reason => reason.Length > 0)
            .Distinct();
        return $"certificate '{peer.Subject}' is not trusted: {string.Join("; ", reasons)}";
    }

    // Server side of a TLS connection opened by this service (the API's gRPC endpoint): the host name is checked by
    // SslStream against the certificate's subjectAltName, the chain against the private CA instead of the system store.
    public bool ValidateServerCertificate(X509Certificate? certificate, SslPolicyErrors errors, ILogger logger)
    {
        string? error;
        if (certificate is null || errors.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable))
        {
            error = "the server did not present a certificate";
        }
        else if (errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch))
        {
            error = $"certificate '{certificate.Subject}' does not match the requested host name";
        }
        else
        {
            using var peer = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
            error = GetValidationError(peer, ServerAuthentication);
        }
        if (error is not null)
        {
            logger.LogError("mTLS: rejected the server certificate: {Reason}", error);
        }
        return error is null;
    }

    // HTTP handler of the gRPC clients: presents this service's certificate and only trusts the private CA.
    public SocketsHttpHandler CreateGrpcClientHandler(ILogger logger)
    {
        return new SocketsHttpHandler
        {
            EnableMultipleHttp2Connections = true,
            SslOptions = new SslClientAuthenticationOptions
            {
                // Always send the certificate, whatever list of acceptable CAs the server announces (or not)
                LocalCertificateSelectionCallback = (_, _, _, _, _) => Certificate,
                RemoteCertificateValidationCallback = (_, certificate, _, errors) => ValidateServerCertificate(certificate, errors, logger),
            },
        };
    }

    public void LogStatus(ILogger logger)
    {
        var remaining = Certificate.NotAfter - DateTime.Now;
        if (remaining < TimeSpan.FromDays(30))
        {
            logger.LogWarning("mTLS enabled: certificate '{Subject}' expires on {NotAfter:yyyy-MM-dd}, renew it", Certificate.Subject, Certificate.NotAfter);
        }
        else
        {
            logger.LogInformation("mTLS enabled: certificate '{Subject}' valid until {NotAfter:yyyy-MM-dd}", Certificate.Subject, Certificate.NotAfter);
        }
    }

    private static void EnsureFileExists(string key, string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new InvalidOperationException($"Mtls:Enable is true but {key} ('{path}') does not exist.");
        }
    }
}

public static class MtlsExtensions
{
    // Kafka (librdkafka reads the PEM files itself): TLS with a client certificate, broker host name verified.
    public static T WithMtls<T>(this T config, MtlsSettings settings) where T : ClientConfig
    {
        if (!settings.Enable)
        {
            return config;
        }
        config.SecurityProtocol = SecurityProtocol.Ssl;
        config.SslCaLocation = settings.CaCertPath;
        config.SslCertificateLocation = settings.CertPath;
        config.SslKeyLocation = settings.KeyPath;
        config.SslEndpointIdentificationAlgorithm = SslEndpointIdentificationAlgorithm.Https;
        return config;
    }

    public static T WithMtls<T>(this T config, IConfiguration configuration) where T : ClientConfig
    {
        return config.WithMtls(MtlsSettings.FromConfiguration(configuration));
    }

    // gRPC clients towards electrostoreAPI: the URL must be https:// once mTLS is enabled.
    public static void UseMtls(this IHttpClientBuilder client, MtlsCertificates? certificates)
    {
        if (certificates is null)
        {
            return;
        }
        client.ConfigurePrimaryHttpMessageHandler(services =>
            certificates.CreateGrpcClientHandler(services.GetRequiredService<ILoggerFactory>().CreateLogger("Mtls")));
    }

    public static MtlsCertificates? LoadMtlsForGrpcClients(this IConfiguration configuration, string apiServiceGrpcUrl)
    {
        var settings = MtlsSettings.FromConfiguration(configuration);
        if (!settings.Enable)
        {
            return null;
        }
        if (!apiServiceGrpcUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Mtls:Enable is true but ApiServiceGrpcUrl ('{apiServiceGrpcUrl}') is not an https:// URL (e.g. https://electrostoreAPI:5001).");
        }
        return MtlsCertificates.Load(settings);
    }
}
