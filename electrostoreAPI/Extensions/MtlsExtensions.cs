using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Confluent.Kafka;
using Microsoft.AspNetCore.Server.Kestrel.Https;

namespace ElectrostoreAPI.Extensions;

// Optional mutual TLS between the internal services: the gRPC endpoint (called by CRON, NOTIF and WORKER) and the
// Kafka connections. Off by default: when the whole stack runs on a single Docker network the traffic never leaves
// the host. The public REST endpoint is not concerned (it stays behind the reverse proxy).
// The certificates are plain PEM files (ca.crt, tls.crt, tls.key: the layout of a Kubernetes TLS secret),
// so they can come from the generator's script, cert-manager, Vault PKI... and be mounted by any container runtime.
public sealed class MtlsSettings
{
    public const string SectionName = "Mtls";
    public const string GrpcEndpointName = "Grpc";

    public bool Enable { get; init; }
    // CA bundle (one or more PEM certificates) the peers' certificates must be issued by.
    public string CaCertPath { get; init; } = "/app/certs/ca.crt";
    // Certificate and private key (PEM) presented by this service.
    public string CertPath { get; init; } = "/app/certs/tls.crt";
    public string KeyPath { get; init; } = "/app/certs/tls.key";
    // Common names / DNS names of the client certificates accepted on the gRPC endpoint. Empty: any certificate
    // issued by the CA (the Kafka broker's certificate included).
    public string[] AllowedClientNames { get; init; } = [];

    public static MtlsSettings FromConfiguration(IConfiguration configuration)
    {
        return configuration.GetSection(SectionName).Get<MtlsSettings>() ?? new MtlsSettings();
    }
}

public sealed class MtlsCertificates
{
    private static readonly Oid ClientAuthentication = new("1.3.6.1.5.5.7.3.2");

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

    // Client certificate presented to the gRPC endpoint: issued by the private CA (the system store is ignored)
    // and, when AllowedClientNames is set, belonging to one of the expected services.
    public bool ValidateClientCertificate(X509Certificate2 certificate, IReadOnlyCollection<string> allowedClientNames, ILogger logger)
    {
        var error = GetValidationError(certificate, ClientAuthentication);
        if (error is null && allowedClientNames.Count > 0 && !GetNames(certificate).Any(name => allowedClientNames.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            error = $"certificate '{certificate.Subject}' is not in Mtls:AllowedClientNames";
        }
        if (error is not null)
        {
            logger.LogWarning("mTLS: rejected a gRPC client: {Reason}", error);
        }
        return error is null;
    }

    public void ConfigureGrpcServer(HttpsConnectionAdapterOptions https, IReadOnlyCollection<string> allowedClientNames, ILogger logger)
    {
        https.ServerCertificate = Certificate;
        https.ClientCertificateMode = ClientCertificateMode.RequireCertificate;
        // Revocation is not checked: the private CA publishes no CRL / OCSP responder
        https.CheckCertificateRevocation = false;
        https.ClientCertificateValidation = (certificate, _, _) => ValidateClientCertificate(certificate, allowedClientNames, logger);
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

    // Common name and DNS subjectAltNames of a certificate.
    private static IEnumerable<string> GetNames(X509Certificate2 certificate)
    {
        var commonName = certificate.GetNameInfo(X509NameType.SimpleName, false);
        if (!string.IsNullOrEmpty(commonName))
        {
            yield return commonName;
        }
        foreach (var extension in certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>())
        {
            foreach (var dnsName in extension.EnumerateDnsNames())
            {
                yield return dnsName;
            }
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

    // Requires a client certificate issued by the private CA on the Kestrel endpoint named "Grpc"
    // (Kestrel:Endpoints:Grpc, which must then be an https:// URL). Returns null when mTLS is disabled.
    public static MtlsCertificates? AddMtlsGrpcServer(this WebApplicationBuilder builder)
    {
        var settings = MtlsSettings.FromConfiguration(builder.Configuration);
        if (!settings.Enable)
        {
            return null;
        }
        var grpcUrl = builder.Configuration[$"Kestrel:Endpoints:{MtlsSettings.GrpcEndpointName}:Url"];
        if (grpcUrl is null || !grpcUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Mtls:Enable is true but Kestrel:Endpoints:{MtlsSettings.GrpcEndpointName}:Url ('{grpcUrl}') is not an https:// URL (e.g. https://0.0.0.0:5001).");
        }
        var certificates = MtlsCertificates.Load(settings);
        builder.Services.AddSingleton(certificates);
        builder.WebHost.ConfigureKestrel((context, kestrel) =>
            kestrel.Configure(context.Configuration.GetSection("Kestrel"), reloadOnChange: true)
                .Endpoint(MtlsSettings.GrpcEndpointName, endpoint =>
                {
                    var logger = kestrel.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("Mtls");
                    certificates.ConfigureGrpcServer(endpoint.HttpsOptions, settings.AllowedClientNames, logger);
                }));
        return certificates;
    }
}
