using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PurviewCopilot.Infrastructure.Auth;
using Xunit;

namespace PurviewCopilot.Tests;

public class CertificatePfxTests
{
    private const string Password = "pfx-test-password";
    private const string Subject = "CN=PGC PFX Test";

    [Fact]
    public void PfxRoundTrip_PreservesThumbprintSubjectAndPrivateKey()
    {
        var directory = Directory.CreateTempSubdirectory("pgc-pfx-");
        var path = Path.Combine(directory.FullName, "round-trip.pfx");

        try
        {
            using var original = CreateCertificate();
            PfxCodec.Save(original, path, Password);

            using var loaded = PfxCodec.Load(path, Password);

            Assert.Equal(original.Thumbprint, loaded.Thumbprint);
            Assert.Equal(Subject, loaded.Subject);
            Assert.True(loaded.HasPrivateKey);
        }
        finally
        {
            TempDirectory.Delete(directory.FullName);
        }
    }

    [Fact]
    public void ServiceImport_WithoutStore_ReadsThePfxWithoutWindowsInstallation()
    {
        var directory = Directory.CreateTempSubdirectory("pgc-pfx-");
        var path = Path.Combine(directory.FullName, "import.pfx");

        try
        {
            using var original = CreateCertificate();
            PfxCodec.Save(original, path, Password);

            var info = new WindowsCertificateService().ImportFromPfx(path, Password, installToStore: false);

            Assert.Equal(original.Thumbprint, info.Thumbprint);
            Assert.True(info.HasPrivateKey);
            Assert.Equal(path, info.StorageLocation);
        }
        finally
        {
            TempDirectory.Delete(directory.FullName);
        }
    }

    [Fact]
    public void WrongPassword_CannotDecodeThePfx()
    {
        var directory = Directory.CreateTempSubdirectory("pgc-pfx-");
        var path = Path.Combine(directory.FullName, "protected.pfx");

        try
        {
            using var original = CreateCertificate();
            PfxCodec.Save(original, path, Password);

            Assert.Throws<CryptographicException>(() => PfxCodec.Load(path, "wrong-password"));
        }
        finally
        {
            TempDirectory.Delete(directory.FullName);
        }
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(Subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }
}
