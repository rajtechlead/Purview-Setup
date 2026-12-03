using PurviewCopilot.Application.Abstractions;

namespace PurviewCopilot.Infrastructure.Security;

/// <summary>
/// Selects the secret protector for the current host. Windows uses DPAPI through the guarded
/// <see cref="DpapiSecretProtector"/>; any other host gets a fail-closed protector that reads
/// unprotected values but refuses to write a secret, so a non-Windows run can never persist
/// ciphertext under the deterministic test key by accident.
/// </summary>
public static class SecretProtection
{
    public static ISecretProtector Default =>
        OperatingSystem.IsWindows()
            ? DpapiSecretProtector.Default
            : UnavailableSecretProtector.Instance;

    private sealed class UnavailableSecretProtector : ISecretProtector
    {
        public static UnavailableSecretProtector Instance { get; } = new();

        public bool IsProtected(string? value) => false;

        public string Protect(string plaintext) =>
            throw new PlatformNotSupportedException(
                "Windows DPAPI is required to protect secrets at rest; this host has no supported protector.");

        // A DPAPI payload cannot be read without Windows; return null rather than hand ciphertext
        // back to a caller that expected a secret. Unprotected values pass through unchanged.
        public string? Unprotect(string? value) =>
            value is not null && value.StartsWith("dpapi:v1:", StringComparison.Ordinal) ? null : value;
    }
}
