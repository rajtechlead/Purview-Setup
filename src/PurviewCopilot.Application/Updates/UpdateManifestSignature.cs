using System.Security.Cryptography;
using System.Text;

namespace PurviewCopilot.Application.Updates;

/// <summary>
/// Detached RSA-PSS signature over the fields that decide what gets downloaded. HTTPS protects the
/// transport; the signature protects against a compromised host or mirror serving a different
/// installer, because the operator ships one public key and never a signing secret.
/// </summary>
public static class UpdateManifestSignature
{
    public static HashAlgorithmName Hash => HashAlgorithmName.SHA256;
    public static RSASignaturePadding Padding => RSASignaturePadding.Pss;

    /// <summary>Order matters: sign and verify must see exactly the same bytes.</summary>
    public static string Canonicalize(UpdateManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        return string.Join('\n',
            "pgc-update-v1",
            manifest.Version.Trim(),
            manifest.DownloadUrl.Trim(),
            manifest.Sha256.Trim().ToLowerInvariant());
    }

    public static string Sign(UpdateManifest manifest, RSA privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        var signature = privateKey.SignData(Encoding.UTF8.GetBytes(Canonicalize(manifest)), Hash, Padding);
        return Convert.ToBase64String(signature);
    }

    public static bool Verify(UpdateManifest manifest, string publicKeyPem)
    {
        if (manifest is null || string.IsNullOrWhiteSpace(manifest.Signature) ||
            string.IsNullOrWhiteSpace(publicKeyPem))
        {
            return false;
        }

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(manifest.Signature);
        }
        catch (FormatException)
        {
            return false;
        }

        using var key = RSA.Create();
        try
        {
            key.ImportFromPem(publicKeyPem);
        }
        catch (ArgumentException)
        {
            return false;
        }

        try
        {
            return key.VerifyData(Encoding.UTF8.GetBytes(Canonicalize(manifest)), signature, Hash, Padding);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
