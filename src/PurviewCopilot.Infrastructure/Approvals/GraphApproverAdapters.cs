using System.Net.Http.Headers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Infrastructure.Approvals;

/// <summary>
/// Reads the connected tenant's users through the registered application (User.Read.All), so the
/// approver list comes from the tenant instead of being typed by hand.
/// </summary>
public sealed class GraphTenantUserDirectory : ITenantUserDirectory
{
    private readonly IGraphTokenSource _tokens;
    private readonly HttpClient _http;

    public GraphTenantUserDirectory(IGraphTokenSource tokens, HttpClient http)
    {
        _tokens = tokens;
        _http = http;
    }

    public async Task<IReadOnlyList<TenantUser>> ListUsersAsync(
        AuthConfiguration auth,
        CancellationToken cancellationToken = default)
    {
        var graph = CloudProfiles.For(auth.Cloud).GraphBaseUrl;
        var users = new List<TenantUser>();

        // One page of up to 999 accounts is enough for picking approvers; $top stays inside the v1.0
        // limit so no advanced query headers are needed.
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{graph}/users?$select=id,displayName,userPrincipalName,accountEnabled&$top=999");

        var token = await _tokens.GetGraphTokenAsync(auth, cancellationToken).ConfigureAwait(false);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Reading tenant users failed with HTTP {(int)response.StatusCode}. Confirm User.Read.All consent.");
        }

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

        if (!document.RootElement.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return users;
        }

        foreach (var user in value.EnumerateArray())
        {
            var upn = Text(user, "userPrincipalName");
            if (string.IsNullOrWhiteSpace(upn)) continue;

            users.Add(new TenantUser(
                Text(user, "id"),
                Text(user, "displayName"),
                upn,
                !user.TryGetProperty("accountEnabled", out var enabled) || enabled.ValueKind != JsonValueKind.False));
        }

        return users.OrderBy(u => u.DisplayName ?? u.UserPrincipalName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}

/// <summary>
/// Sends approval mail as the configured mailbox of the registered application (Mail.Send). The body
/// carries the decision links, and the plan JSON travels as an attachment when requested.
/// </summary>
public sealed class GraphApprovalMailer : IApprovalMailer
{
    private readonly IGraphTokenSource _tokens;
    private readonly HttpClient _http;

    public GraphApprovalMailer(IGraphTokenSource tokens, HttpClient http)
    {
        _tokens = tokens;
        _http = http;
    }

    public async Task SendAsync(
        AuthConfiguration auth,
        string fromMailbox,
        ApprovalMailMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (string.IsNullOrWhiteSpace(fromMailbox))
        {
            throw new InvalidOperationException("Set the mailbox the application sends approval mail from.");
        }

        var graph = CloudProfiles.For(auth.Cloud).GraphBaseUrl;
        var payload = BuildPayload(message);
        var token = await _tokens.GetGraphTokenAsync(auth, cancellationToken).ConfigureAwait(false);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{graph}/users/{Uri.EscapeDataString(fromMailbox.Trim())}/sendMail")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Sending approval mail to {message.To} failed with HTTP {(int)response.StatusCode}. " +
                "Confirm Mail.Send consent and that the mailbox exists.");
        }
    }

    private static string BuildPayload(ApprovalMailMessage message)
    {
        var attachmentNodes = new JsonArray();
        foreach (var attachment in message.Attachments)
        {
            attachmentNodes.Add(new JsonObject
            {
                ["@odata.type"] = "#microsoft.graph.fileAttachment",
                ["name"] = attachment.FileName,
                ["contentType"] = attachment.ContentType,
                ["contentBytes"] = attachment.Base64Content
            });
        }

        var body = new JsonObject
        {
            ["subject"] = message.Subject,
            ["body"] = new JsonObject
            {
                ["contentType"] = "HTML",
                ["content"] = message.HtmlBody
            },
            ["toRecipients"] = new JsonArray(new JsonObject
            {
                ["emailAddress"] = new JsonObject { ["address"] = message.To }
            })
        };

        if (attachmentNodes.Count > 0) body["attachments"] = attachmentNodes;

        return new JsonObject
        {
            ["message"] = body,
            ["saveToSentItems"] = true
        }.ToJsonString();
    }
}

/// <summary>
/// Reads replies to approval requests from the approval mailbox (Mail.Read) so an approver who replies
/// "approved" or "denied" is picked up when the buttons cannot be used.
/// </summary>
public sealed class GraphApprovalInbox : IApprovalInbox
{
    private readonly IGraphTokenSource _tokens;
    private readonly HttpClient _http;

    public GraphApprovalInbox(IGraphTokenSource tokens, HttpClient http)
    {
        _tokens = tokens;
        _http = http;
    }

    public async Task<IReadOnlyList<ApprovalInboxMessage>> ListAsync(
        AuthConfiguration auth,
        string mailbox,
        DateTimeOffset sinceUtc,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mailbox))
        {
            throw new InvalidOperationException("Set the mailbox the application reads approval replies from.");
        }

        var graph = CloudProfiles.For(auth.Cloud).GraphBaseUrl;
        var since = sinceUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        var url = $"{graph}/users/{Uri.EscapeDataString(mailbox.Trim())}/mailFolders/inbox/messages" +
                  $"?$filter=receivedDateTime ge {since}" +
                  "&$select=id,subject,body,from,receivedDateTime&$top=50";

        var token = await _tokens.GetGraphTokenAsync(auth, cancellationToken).ConfigureAwait(false);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Reading the approval mailbox failed with HTTP {(int)response.StatusCode}. Confirm Mail.Read consent.");
        }

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

        var messages = new List<ApprovalInboxMessage>();
        if (!document.RootElement.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return messages;
        }

        foreach (var item in value.EnumerateArray())
        {
            var from = item.TryGetProperty("from", out var fromNode) &&
                       fromNode.TryGetProperty("emailAddress", out var address) &&
                       address.TryGetProperty("address", out var addressValue)
                ? addressValue.GetString() ?? string.Empty
                : string.Empty;

            var body = item.TryGetProperty("body", out var bodyNode) &&
                       bodyNode.TryGetProperty("content", out var content)
                ? content.GetString() ?? string.Empty
                : string.Empty;

            var received = item.TryGetProperty("receivedDateTime", out var receivedNode) &&
                           DateTimeOffset.TryParse(receivedNode.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
                ? parsed
                : DateTimeOffset.UtcNow;

            messages.Add(new ApprovalInboxMessage(
                item.TryGetProperty("id", out var id) ? id.GetString() ?? string.Empty : string.Empty,
                from,
                item.TryGetProperty("subject", out var subject) ? subject.GetString() ?? string.Empty : string.Empty,
                body,
                received));
        }

        return messages;
    }
}
