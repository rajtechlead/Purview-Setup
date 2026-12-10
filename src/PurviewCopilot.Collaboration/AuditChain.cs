using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PurviewCopilot.Collaboration;

/// <summary>
/// Canonical hash for one shared audit entry. The chain is per tenant and independent of insertion
/// identifiers, so an edited, deleted or reordered row is detected at the first affected sequence.
/// </summary>
/// <summary>One audit entry as the chain sees it: the values that the hash covers.</summary>
public sealed record AuditLink(
    string PreviousHash,
    string TenantId,
    int Sequence,
    DateTimeOffset AtUtc,
    string Actor,
    string Action,
    string Subject,
    string Detail);

public static class AuditChain
{
    public const string Genesis = "";

    public static string Compute(AuditLink link)
    {
        var canonical = string.Join(
            '\u001f',
            link.PreviousHash ?? string.Empty,
            link.TenantId ?? string.Empty,
            link.Sequence.ToString(CultureInfo.InvariantCulture),
            link.AtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            link.Actor ?? string.Empty,
            link.Action ?? string.Empty,
            link.Subject ?? string.Empty,
            link.Detail ?? string.Empty);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
