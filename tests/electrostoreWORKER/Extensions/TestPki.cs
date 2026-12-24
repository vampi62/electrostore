using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ElectrostoreWORKER.Tests.Extensions;

// Small in-memory PKI for the mTLS tests: a CA and certificates issued by it, written as PEM files on demand
// (same layout as the generator's generate-mtls-certs.sh: ca.crt, tls.crt, tls.key).
public sealed class TestPki : IDisposable
{
    public static readonly Oid ServerAuth = new("1.3.6.1.5.5.7.3.1");
    public static readonly Oid ClientAuth = new("1.3.6.1.5.5.7.3.2");

    private readonly List<IDisposable> _disposables = [];
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mtls-tests-" + Guid.NewGuid());

    public X509Certificate2 Ca { get; }
    public X509Certificate2Collection CaCollection => [X509CertificateLoader.LoadCertificate(Ca.RawData)];

    public TestPki(string caName = "Test CA")
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={caName}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        Ca = Track(request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddYears(5)));
        Directory.CreateDirectory(_directory);
    }

    public X509Certificate2 Issue(
        string commonName,
        string[]? dnsNames = null,
        Oid[]? usages = null,
        DateTimeOffset? notBefore = null,
        DateTimeOffset? notAfter = null)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={commonName}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        var ekus = new OidCollection();
        foreach (var usage in usages ?? [ServerAuth, ClientAuth])
        {
            ekus.Add(usage);
        }
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(ekus, false));
        var san = new SubjectAlternativeNameBuilder();
        foreach (var dnsName in dnsNames ?? [commonName])
        {
            san.AddDnsName(dnsName);
        }
        request.CertificateExtensions.Add(san.Build());

        using var issued = request.Create(
            Ca,
            notBefore ?? DateTimeOffset.UtcNow.AddDays(-1),
            notAfter ?? DateTimeOffset.UtcNow.AddYears(1),
            RandomNumberGenerator.GetBytes(16));
        var withKey = issued.CopyWithPrivateKey(key);
        if (OperatingSystem.IsWindows())
        {
            // SslStream on Windows needs a persisted key
            using var ephemeral = withKey;
            withKey = X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pkcs12), null);
        }
        return Track(withKey);
    }

    // Writes ca.crt, tls.crt and tls.key in a new folder and returns their paths.
    public (string CaCertPath, string CertPath, string KeyPath) WritePemFiles(X509Certificate2 certificate)
    {
        var folder = Path.Combine(_directory, Guid.NewGuid().ToString());
        Directory.CreateDirectory(folder);
        var caCertPath = Path.Combine(folder, "ca.crt");
        var certPath = Path.Combine(folder, "tls.crt");
        var keyPath = Path.Combine(folder, "tls.key");
        File.WriteAllText(caCertPath, Ca.ExportCertificatePem());
        File.WriteAllText(certPath, certificate.ExportCertificatePem());
        using var key = certificate.GetECDsaPrivateKey() ?? throw new InvalidOperationException("certificate without an EC private key");
        File.WriteAllText(keyPath, key.ExportPkcs8PrivateKeyPem());
        return (caCertPath, certPath, keyPath);
    }

    private X509Certificate2 Track(X509Certificate2 certificate)
    {
        _disposables.Add(certificate);
        return certificate;
    }

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
