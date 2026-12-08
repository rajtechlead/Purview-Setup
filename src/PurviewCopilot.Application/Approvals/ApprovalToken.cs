using System.Security.Cryptography;
using System.Text;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Approvals;

/// <summary>
/// One-time invitation tokens and plan-bound decision tokens. The invitation token is mailed once and
/// stored only as a hash. A decision token is derived from that hash plus the invitation and plan ids,
/// so it is stateless to verify, cannot be forged without the stored invitation, and approves exactly
/// one plan. Single use is enforced by the decision store, not by the token.
/// </summary>
public static class ApprovalToken
{
    public static string Create() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public static bool HashMatches(string? storedHash, string suppliedHash) =>
        !string.IsNullOrWhiteSpace(storedHash) &&
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(storedHash.ToLowerInvariant()),
            Encoding.ASCII.GetBytes(suppliedHash.ToLowerInvariant()));

    /// <summary>Derives the decision token for one approver and one plan from the stored invite hash.</summary>
    public static string CreateDecisionToken(ApproverInvitation invitation, Guid planId)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        var material = $"{invitation.TokenHash}|{invitation.Id:N}|{planId:N}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)))[..32].ToLowerInvariant();
    }

    public static bool DecisionTokenMatches(ApproverInvitation invitation, Guid planId, string? token) =>
        !string.IsNullOrWhiteSpace(token) &&
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(CreateDecisionToken(invitation, planId)),
            Encoding.ASCII.GetBytes(token.Trim().ToLowerInvariant()));
}

/// <summary>Builds the accept and decide links that are mailed to approvers.</summary>
public static class ApprovalLinks
{
    public static string Accept(Uri baseUri, string invitationToken) =>
        $"{baseUri.AbsoluteUri.TrimEnd('/')}?accept={Uri.EscapeDataString(invitationToken)}";

    public static string Decide(Uri baseUri, string decisionToken, Guid planId, ApprovalDecision decision) =>
        $"{baseUri.AbsoluteUri.TrimEnd('/')}?token={Uri.EscapeDataString(decisionToken)}" +
        $"&plan={planId:N}&decision={Word(decision)}";

    public static string Word(ApprovalDecision decision) => decision switch
    {
        ApprovalDecision.Approve => "approve",
        ApprovalDecision.Reject => "deny",
        _ => "changes"
    };

    public static bool TryParseDecision(string? value, out ApprovalDecision decision)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "approve":
            case "approved":
                decision = ApprovalDecision.Approve;
                return true;
            case "deny":
            case "denied":
            case "reject":
            case "rejected":
                decision = ApprovalDecision.Reject;
                return true;
            case "changes":
            case "change":
                decision = ApprovalDecision.RequestChanges;
                return true;
            default:
                decision = ApprovalDecision.Approve;
                return false;
        }
    }
}
