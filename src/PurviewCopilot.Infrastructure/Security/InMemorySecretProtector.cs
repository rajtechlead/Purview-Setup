using System.Security.Cryptography;
using System.Text;
using PurviewCopilot.Application.Abstractions;

namespace PurviewCopilot.Infrastructure.Security;

/// <summary>
/// Deterministic, authenticated protector for tests and offline demos. It uses a fixed AES key
/// and HMAC key, so equal plaintext always produces equal ciphertext; that is what makes it
/// reproducible, and also why it must never protect a real secret. It exists so persistence and
/// tamper paths can be exercised on any host without a Windows user profile.
/// </summary>
public sealed class InMemorySecretProtector : ISecretProtector
{
    public const string Prefix = "test:v1:";

    /// <summary>Shared instance; the fixed keys are immutable.</summary>
    public static InMemorySecretProtector Default { get; } = new();

    private static readonly byte[] Key =
        SHA256.HashData(Encoding.UTF8.GetBytes("purview-copilot in-memory test protector v1"));

    private static readonly byte[] HmacKey =
        SHA256.HashData(Encoding.UTF8.GetBytes("purview-copilot in-memory test protector hmac v1"));

    private const int TagLength = 32;

    public bool IsProtected(string? value) =>
        value is not null && value.StartsWith(Prefix, StringComparison.Ordinal);

    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return plaintext;

        using var aes = Aes.Create();
        aes.Key = Key;
        aes.IV = Key[..16];
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;

        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = aes.EncryptCbc(plain, aes.IV, PaddingMode.PKCS7);
        var tag = HMACSHA256.HashData(HmacKey, cipher);

        var payload = new byte[cipher.Length + TagLength];
        cipher.CopyTo(payload, 0);
        tag.CopyTo(payload, cipher.Length);
        return Prefix + Convert.ToBase64String(payload);
    }

    public string? Unprotect(string? value)
    {
        if (!IsProtected(value)) return value;

        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(value![Prefix.Length..]);
        }
        catch (FormatException)
        {
            return null;
        }

        if (payload.Length <= TagLength) return null;

        var cipher = payload[..^TagLength];
        var tag = payload[^TagLength..];
        var expected = HMACSHA256.HashData(HmacKey, cipher);
        if (!CryptographicOperations.FixedTimeEquals(tag, expected)) return null;

        try
        {
            using var aes = Aes.Create();
            aes.Key = Key;
            aes.IV = Key[..16];
            var plain = aes.DecryptCbc(cipher, aes.IV, PaddingMode.PKCS7);
            return Encoding.UTF8.GetString(plain);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
