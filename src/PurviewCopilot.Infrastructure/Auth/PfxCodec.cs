using System.Security.Cryptography.X509Certificates;

namespace PurviewCopilot.Infrastructure.Auth;

/// <summary>
/// Platform-neutral PKCS#12 encoding and decoding. The Windows certificate store is only involved
/// when a caller asks to install the imported certificate.
/// </summary>
public static class PfxCodec
{
    public static X509Certificate2 Load(string path, string? password)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("PFX file not found.", path);

        return X509CertificateLoader.LoadPkcs12FromFile(
            path,
            password,
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.UserKeySet);
    }

    public static void Save(X509Certificate2 certificate, string path, string? password)
    {
        var bytes = certificate.Export(X509ContentType.Pfx, password);
        File.WriteAllBytes(path, bytes);
    }
}
