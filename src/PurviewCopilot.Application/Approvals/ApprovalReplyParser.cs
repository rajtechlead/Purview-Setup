using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Approvals;

/// <summary>What a reply to an approval mail asked for. Data only; nothing is decided here.</summary>
public sealed record ApprovalReply(bool HasDecision, ApprovalDecision Decision, Guid? PlanId, string? Token, string Comment);

/// <summary>
/// The fallback path: an approver replies to the approval mail with "approved" or "denied" instead of
/// using the buttons. The quoted mail carries the decision link, so the plan and token are read from
/// the reply body; a reply that carries no decision is left alone as ordinary mail.
/// </summary>
public static partial class ApprovalReplyParser
{
    private const int MatchTimeoutMs = 250;

    [GeneratedRegex(@"token=([0-9a-fA-F]{32})", RegexOptions.None, MatchTimeoutMs)]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"plan=([0-9a-fA-F]{32})", RegexOptions.None, MatchTimeoutMs)]
    private static partial Regex PlanPattern();

    [GeneratedRegex(@"\bapprov(e|ed)\b", RegexOptions.IgnoreCase, MatchTimeoutMs)]
    private static partial Regex ApprovePattern();

    [GeneratedRegex(@"\b(deny|denied|reject(ed)?)\b", RegexOptions.IgnoreCase, MatchTimeoutMs)]
    private static partial Regex DenyPattern();

    [GeneratedRegex(@"\b(request(ed)? changes|changes requested)\b", RegexOptions.IgnoreCase, MatchTimeoutMs)]
    private static partial Regex ChangesPattern();

    public static ApprovalReply Parse(string? subject, string? body)
    {
        var text = $"{subject}\n{body}";
        var head = FirstLines(text, 6);
        var isDecisionText = true;

        ApprovalDecision decision;
        if (ChangesPattern().IsMatch(head)) decision = ApprovalDecision.RequestChanges;
        else if (ApprovePattern().IsMatch(head)) decision = ApprovalDecision.Approve;
        else if (DenyPattern().IsMatch(head)) decision = ApprovalDecision.Reject;
        else
        {
            decision = ApprovalDecision.Approve;
            isDecisionText = false;
        }

        var token = TokenPattern().Match(text);
        var plan = PlanPattern().Match(text);

        return new ApprovalReply(
            isDecisionText && token.Success && plan.Success &&
            Guid.TryParseExact(plan.Groups[1].Value, "N", out _),
            decision,
            PlanPattern().IsMatch(text) && Guid.TryParseExact(plan.Groups[1].Value, "N", out var planId) ? planId : null,
            token.Success ? token.Groups[1].Value.ToLowerInvariant() : null,
            Comment: BuildComment(head, decision));
    }

    /// <summary>Only the first lines are read as the answer, so a quoted "approved" history cannot decide.</summary>
    private static string FirstLines(string text, int count) =>
        string.Join('\n', text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Take(count)
            .Select(line => line.Trim()));

    private static string BuildComment(string head, ApprovalDecision decision)
    {
        var marker = decision switch
        {
            ApprovalDecision.Approve => ApprovePattern(),
            ApprovalDecision.Reject => DenyPattern(),
            _ => ChangesPattern()
        };

        var line = head.Split('\n').FirstOrDefault(l => marker.IsMatch(l));
        if (string.IsNullOrWhiteSpace(line)) return string.Empty;

        var remainder = marker.Replace(line, string.Empty).Trim(' ', '-', ':', '.', ',', '>');
        return WebUtility.HtmlEncode(remainder).Length > 400 ? remainder[..400] : remainder;
    }
}
