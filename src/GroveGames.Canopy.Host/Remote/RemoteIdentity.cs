using System.Buffers.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Remote;

// The key this Canopy is known by to the devices it is paired with. Losing the file means pairing again.
public sealed class RemoteIdentity : IDisposable
{
    private const string FileName = "identity.pem";
    private static readonly DateTimeOffset s_validFrom = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_validUntil = new(2120, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly X509Certificate2 _certificate;
    private readonly string _fingerprint;

    public string Fingerprint => _fingerprint;
    internal X509Certificate2 Certificate => _certificate;

    private RemoteIdentity(X509Certificate2 certificate)
    {
        _certificate = certificate;
        _fingerprint = GetFingerprint(certificate);
    }

    public static RemoteIdentity Load(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var path = Path.Combine(directory, FileName);

        if (!File.Exists(path))
        {
            Create(path);
        }

        try
        {
            return Read(path);
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            // A broken key cannot be repaired.
            Create(path);
            return Read(path);
        }
    }

    public void Dispose()
    {
        _certificate.Dispose();
    }

    // Of the key alone, so it stays the same if the certificate around it is ever renewed.
    internal static string GetFingerprint(X509Certificate2 certificate)
    {
        return Base64Url.EncodeToString(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
    }

    private static RemoteIdentity Read(string path)
    {
        var pem = File.ReadAllText(path);
        return new RemoteIdentity(Import(X509Certificate2.CreateFromPem(pem, pem)));
    }

    private static void Create(string path)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var certificate = new CertificateRequest("CN=Canopy", key, HashAlgorithmName.SHA256).CreateSelfSigned(s_validFrom, s_validUntil);
        var temporary = path + ".new";

        using (var writer = new StreamWriter(PrivateFiles.Open(temporary, FileMode.Create)))
        {
            writer.WriteLine(certificate.ExportCertificatePem());
            writer.WriteLine(key.ExportPkcs8PrivateKeyPem());
        }

        File.Move(temporary, path, overwrite: true);
    }

    // Windows does not use a key for TLS that exists only in memory.
    private static X509Certificate2 Import(X509Certificate2 certificate)
    {
        if (!OperatingSystem.IsWindows())
        {
            return certificate;
        }

        using (certificate)
        {
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
        }
    }
}
