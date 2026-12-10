using System.Net;
using System.Text;
using System.Text.Json;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Approvals;

/// <summary>
/// Builds the mail an approver receives: the change in what/why/how form, the implementation steps,
/// the risks and validation, the rollback, and a button per decision. One message per approver,
/// because each decision link is bound to that approver's invitation. The optional attachment carries
/// the plan JSON for anyone who wants the raw detail.
/// </summary>
public static class ApprovalMailBuilder
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static ApprovalMailMessage BuildInvitation(
        ApproverInvitation invitation,
        string invitationToken,
        Uri acceptBaseUrl,
        string organisation)
    {
        ArgumentNullException.ThrowIfNull(invitation);

        var link = ApprovalLinks.Accept(acceptBaseUrl, invitationToken);
        var subject = $"You are invited to approve changes for {organisation}";
        var text =
            $"""
            Hello {invitation.DisplayName},

            {organisation} has invited you to act as a change approver in the role of {invitation.Role}.
            Approval requests are sent to this address, and each one carries Approve and Deny buttons.

            Accept the invitation:
            {link}

            If you were not expecting this, ignore this message and tell your administrator.
            """;

        var html = Html(subject,
            $"""
            <p>Hello {E(invitation.DisplayName)},</p>
            <p>{E(organisation)} has invited you to act as a change approver in the role of
               <strong>{E(invitation.Role)}</strong>. Approval requests are sent to this address, and
               each one carries <strong>Approve</strong> and <strong>Deny</strong> buttons.</p>
            <p><a class="button" href="{E(link)}">Accept the invitation</a></p>
            <p class="muted">If you were not expecting this, ignore this message and tell your administrator.</p>
            """);

        return new ApprovalMailMessage(invitation.Upn, subject, text, html, Array.Empty<ApprovalMailAttachment>());
    }

    public static IReadOnlyList<ApprovalMailMessage> BuildRequest(
        ChangePlan plan,
        string planHash,
        IReadOnlyList<ApproverInvitation> recipients,
        Uri decisionBaseUrl,
        string organisation,
        bool attachPlan = true,
        ApprovalRequest? approval = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(recipients);

        var messages = new List<ApprovalMailMessage>(recipients.Count);
        var subject = $"Approval requested: {plan.Title} ({organisation})";

        foreach (var recipient in recipients)
        {
            var token = ApprovalToken.CreateDecisionToken(recipient, plan.Id);
            var approve = ApprovalLinks.Decide(decisionBaseUrl, token, plan.Id, ApprovalDecision.Approve);
            var deny = ApprovalLinks.Decide(decisionBaseUrl, token, plan.Id, ApprovalDecision.Reject);
            var changes = ApprovalLinks.Decide(decisionBaseUrl, token, plan.Id, ApprovalDecision.RequestChanges);

            var mail = new MailParts(
                plan, planHash, recipient, organisation, approve, deny, changes, approval);
            var text = TextBody(mail);
            var html = HtmlBody(mail);

            var attachments = attachPlan
                ? new[]
                {
                    new ApprovalMailAttachment(
                        $"plan-{plan.Id:N}.json",
                        "application/json",
                        Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(plan, Json))))
                }
                : Array.Empty<ApprovalMailAttachment>();

            messages.Add(new ApprovalMailMessage(recipient.Upn, subject, text, html, attachments));
        }

        return messages;
    }

    /// <summary>The inputs both mail bodies read, so neither needs a long parameter list.</summary>
    private sealed record MailParts(
        ChangePlan Plan,
        string PlanHash,
        ApproverInvitation Recipient,
        string Organisation,
        string ApproveUrl,
        string DenyUrl,
        string ChangesUrl,
        ApprovalRequest? Approval);

    private static string TextBody(MailParts mail)
    {
        var plan = mail.Plan;
        var planHash = mail.PlanHash;
        var recipient = mail.Recipient;
        var organisation = mail.Organisation;
        var approve = mail.ApproveUrl;
        var deny = mail.DenyUrl;
        var changes = mail.ChangesUrl;
        var approval = mail.Approval;

        var text = new StringBuilder();
        text.AppendLine($"Hello {recipient.DisplayName},");
        text.AppendLine();
        text.AppendLine(StageLine(recipient, organisation));
        text.AppendLine(PlanStageLine(approval));
        text.AppendLine();
        text.AppendLine("WHAT");
        text.AppendLine($"  {plan.Title} — {plan.Operations.Count} operation(s) in {plan.Mode} mode.");
        foreach (var operation in plan.Operations.Take(15))
        {
            text.AppendLine($"  - {operation.Id}: {operation.Action} {operation.Target}" +
                            $"{(operation.IsDestructive ? " (destructive)" : string.Empty)}");
        }
        if (plan.Operations.Count > 15) text.AppendLine($"  … {plan.Operations.Count - 15} more in the attachment.");
        text.AppendLine();
        text.AppendLine("WHY");
        text.AppendLine(Indent(plan.Impact.ExecutiveSummary));
        text.AppendLine();
        text.AppendLine("HOW");
        text.AppendLine(Indent(plan.Impact.TechnicalSummary));
        text.AppendLine();
        AppendList(text, "VALIDATION", plan.Impact.ValidationSteps);
        AppendList(text, "RISKS", plan.Impact.Risks);
        AppendList(text, "ROLLBACK", plan.Impact.RollbackSteps);
        text.AppendLine();
        text.AppendLine($"Business impact: {plan.Impact.BusinessImpact}");
        text.AppendLine($"Security impact: {plan.Impact.SecurityImpact}");
        text.AppendLine($"Compliance impact: {plan.Impact.ComplianceImpact}");
        text.AppendLine();
        text.AppendLine($"Plan {plan.Id} · hash {Short(planHash)} · created {plan.CreatedUtc:u} by {plan.CreatedBy}");
        text.AppendLine();
        text.AppendLine("APPROVE");
        text.AppendLine(approve);
        text.AppendLine();
        text.AppendLine("DENY");
        text.AppendLine(deny);
        text.AppendLine();
        text.AppendLine("REQUEST CHANGES");
        text.AppendLine(changes);
        text.AppendLine();
        text.AppendLine("If the buttons do not work, reply to this message with approved or denied in the first"
                        + " line and keep the original text: the reply is matched to this request.");
        return text.ToString();
    }

    private static string HtmlBody(MailParts mail)
    {
        var plan = mail.Plan;
        var planHash = mail.PlanHash;
        var recipient = mail.Recipient;
        var organisation = mail.Organisation;
        var approve = mail.ApproveUrl;
        var deny = mail.DenyUrl;
        var changes = mail.ChangesUrl;
        var approval = mail.Approval;

        var operations = new StringBuilder();
        foreach (var operation in plan.Operations.Take(15))
        {
            operations.Append($"<li><code>{E(operation.Id)}</code> {E(operation.Action.ToString())} " +
                              $"{E(operation.Target)}{(operation.IsDestructive ? " <strong>(destructive)</strong>" : string.Empty)}</li>");
        }
        if (plan.Operations.Count > 15)
        {
            operations.Append($"<li>… {plan.Operations.Count - 15} more in the attached plan</li>");
        }

        var html = new StringBuilder();
        html.AppendLine("<h2>What</h2>");
        html.AppendLine($"<p><strong>{E(plan.Title)}</strong> — {plan.Operations.Count} operation(s) in {E(plan.Mode.ToString())} mode.</p>");
        html.AppendLine($"<ul>{operations}</ul>");
        html.AppendLine("<h2>Why</h2>");
        html.AppendLine($"<p>{E(plan.Impact.ExecutiveSummary)}</p>");
        html.AppendLine("<h2>How</h2>");
        html.AppendLine($"<p>{E(plan.Impact.TechnicalSummary)}</p>");
        html.Append(HtmlList("Validation", plan.Impact.ValidationSteps));
        html.Append(HtmlList("Risks", plan.Impact.Risks));
        html.Append(HtmlList("Rollback", plan.Impact.RollbackSteps));
        html.AppendLine($"<p class=\"muted\">Business {E(plan.Impact.BusinessImpact)} · Security {E(plan.Impact.SecurityImpact)} · " +
                        $"Compliance {E(plan.Impact.ComplianceImpact)}</p>");
        html.AppendLine($"<p class=\"muted\">Plan {plan.Id} · hash {Short(planHash)} · created {plan.CreatedUtc:u} by {E(plan.CreatedBy)}</p>");
        html.AppendLine("<p class=\"actions\">" +
                        $"<a class=\"button ok\" href=\"{E(approve)}\">Approve</a>" +
                        $"<a class=\"button bad\" href=\"{E(deny)}\">Deny</a>" +
                        $"<a class=\"button\" href=\"{E(changes)}\">Request changes</a></p>");
        html.AppendLine("<p class=\"muted\">If the buttons do not work, reply to this message with approved or denied in the " +
                        "first line and keep the original text: the reply is matched to this request.</p>");

        var heading = $"Approval requested: {plan.Title}";
        return Html(heading,
            $"<p>Hello {E(recipient.DisplayName)},</p>" +
            $"<p>{E(StageLine(recipient, organisation))}</p>" +
            $"<p class=\"muted\">{E(PlanStageLine(approval))}</p>" +
            html);
    }

    /// <summary>
    /// Says which stage this recipient's role decides, so nobody expects a CAB approval to satisfy
    /// the security gate: a decision counts only while the plan is on that role's stage.
    /// </summary>
    private static string StageLine(ApproverInvitation recipient, string organisation) =>
        ApprovalRoleStage.For(recipient.Role) is { } stage
            ? $"{organisation} asks you, as {recipient.Role}, to decide the {ApprovalRoleStage.Label(stage)} stage " +
              "of this change. A decision counts only while the plan is on that stage; at any other stage it " +
              "is refused and the link keeps working, so you can decide when the plan reaches your stage."
            : $"{organisation} asks you, as {recipient.Role}, to approve or deny this change.";

    /// <summary>
    /// Says where the plan's approval stands, so a recipient can see that a decision will not be
    /// recorded while the request is unsubmitted or already final.
    /// </summary>
    private static string PlanStageLine(ApprovalRequest? approval) => approval switch
    {
        null => "This plan has no approval request yet. A decision cannot be recorded until the plan is submitted for approval.",
        { State: ApprovalState.Draft } =>
            "The plan's approval request has not been submitted yet. A decision cannot be recorded until it is.",
        { State: ApprovalState.Approved or ApprovalState.Applied } =>
            "The plan's approval is already complete.",
        { State: ApprovalState.Rejected or ApprovalState.RolledBack } =>
            $"The plan's approval is already final ({approval.State}).",
        _ => $"Current plan stage: {ApprovalRoleStage.Label(ApprovalWorkflow.CurrentStage(approval))}. " +
             "A decision is recorded only while the plan is on your stage."
    };

    private static string HtmlList(string title, IReadOnlyList<string> items) =>
        items.Count == 0
            ? string.Empty
            : $"<h2>{E(title)}</h2><ul>{string.Concat(items.Select(item => $"<li>{E(item)}</li>"))}</ul>";

    private static void AppendList(StringBuilder text, string title, IReadOnlyList<string> items)
    {
        if (items.Count == 0) return;

        text.AppendLine(title);
        foreach (var item in items) text.AppendLine($"  - {item}");
        text.AppendLine();
    }

    private static string Html(string heading, string body) =>
        "<!doctype html><html><head><meta charset=\"utf-8\"><style>" +
        "body { font-family: Segoe UI, Arial, sans-serif; color: #10182e; }" +
        "h1 { font-size: 20px; } h2 { font-size: 14px; margin-bottom: 4px; }" +
        ".muted { color: #4c5b73; font-size: 12px; }" +
        ".actions { margin: 18px 0; }" +
        ".button { display: inline-block; padding: 9px 18px; margin-right: 8px; border-radius: 6px;" +
        "background: #0b63c5; color: #ffffff; text-decoration: none; font-weight: 600; }" +
        ".button.ok { background: #146b33; } .button.bad { background: #b3261e; }" +
        "code { font-family: Consolas, monospace; }" +
        "</style></head><body><h1>" + E(heading) + "</h1>" + body + "</body></html>";

    private static string Indent(string value) =>
        string.Join(Environment.NewLine, (value ?? string.Empty).Split('\n').Select(line => "  " + line.TrimEnd()));

    private static string Short(string? hash) =>
        string.IsNullOrWhiteSpace(hash) ? "(none)" : hash[..Math.Min(12, hash.Length)];

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
