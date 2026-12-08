using System.Net;
using System.Text;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Infrastructure.Approvals;

/// <summary>One click on an approval link, before any decision is recorded.</summary>
public sealed record ApprovalLinkRequest(
    string? InvitationToken,
    string? DecisionToken,
    Guid? PlanId,
    ApprovalDecision Decision,
    bool HasDecision);

/// <summary>
/// The reference endpoint for the Approve and Deny buttons: a loopback HTTP listener the desktop app
/// hosts while it is open. It only works for a recipient who can reach this workstation, so the mail
/// link base is configurable — pointing it at a customer-hosted endpoint is the production path. The
/// decision itself is made by the caller through <see cref="Application.Approvals.ApproverWorkflow"/>,
/// which is why this class only parses the link and renders the answer.
/// </summary>
public sealed class ApprovalLinkListener : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Func<ApprovalLinkRequest, Task<string>> _handle;
    private Task? _loop;
    private bool _disposed;

    public ApprovalLinkListener(Uri baseUrl, Func<ApprovalLinkRequest, Task<string>> handle)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        _handle = handle ?? throw new ArgumentNullException(nameof(handle));

        BaseUrl = baseUrl;
        var prefix = baseUrl.GetLeftPart(UriPartial.Path);
        if (!prefix.EndsWith('/')) prefix += "/";
        _listener.Prefixes.Add(prefix);
    }

    public Uri BaseUrl { get; }

    public bool IsRunning { get; private set; }

    public string? LastError { get; private set; }

    public void Start()
    {
        if (IsRunning) return;

        try
        {
            _listener.Start();
            IsRunning = true;
            LastError = null;
            _loop = Task.Run(AcceptLoopAsync);
        }
        catch (Exception ex) when (ex is HttpListenerException or InvalidOperationException or UnauthorizedAccessException)
        {
            // A reserved or busy port is an operator problem, not a crash: report it where the page
            // shows status and leave the reply fallback in place.
            LastError = $"The local approval listener could not start on {BaseUrl}: {ex.Message}";
            IsRunning = false;
        }
    }

    public void Stop()
    {
        if (!IsRunning) return;

        IsRunning = false;
        try
        {
            _listener.Stop();
        }
        catch (ObjectDisposedException)
        {
            // Already torn down.
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (IsRunning)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            await RespondAsync(context).ConfigureAwait(false);
        }
    }

    private async Task RespondAsync(HttpListenerContext context)
    {
        string message;
        var status = 200;

        try
        {
            var request = Parse(context.Request.Url);
            if (request is null)
            {
                status = 400;
                message = "This approval link is not complete. Open the Approve or Deny button from the approval mail.";
            }
            else
            {
                message = await _handle(request).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            status = 500;
            message = $"The approval could not be recorded: {ex.Message}";
        }

        var html = Page(message, status == 200);
        var bytes = Encoding.UTF8.GetBytes(html);

        try
        {
            context.Response.StatusCode = status;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Close();
        }
    }

    /// <summary>Parses the query string the mail buttons carry.</summary>
    public static ApprovalLinkRequest? Parse(Uri? url)
    {
        if (url is null) return null;

        var query = System.Web.HttpUtility.ParseQueryString(url.Query);
        var accept = query["accept"];
        if (!string.IsNullOrWhiteSpace(accept))
        {
            return new ApprovalLinkRequest(accept.Trim(), null, null, ApprovalDecision.Approve, true);
        }

        var token = query["token"];
        var planText = query["plan"];
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(planText) ||
            !Guid.TryParseExact(planText, "N", out var planId))
        {
            return null;
        }

        if (!Application.Approvals.ApprovalLinks.TryParseDecision(query["decision"], out var decision))
        {
            return null;
        }

        return new ApprovalLinkRequest(null, token.Trim(), planId, decision, true);
    }

    private static string Page(string message, bool ok) =>
        "<!doctype html><html><head><meta charset=\"utf-8\"><title>Purview change approval</title>" +
        "<style>" +
        "body { font-family: Segoe UI, Arial, sans-serif; background: #f4f6fa; color: #10182e; margin: 0; }" +
        "main { max-width: 620px; margin: 12vh auto; background: #fff; border: 1px solid #c9d4e4;" +
        "border-radius: 10px; padding: 28px; }" +
        "h1 { font-size: 20px; margin-top: 0; color: " + (ok ? "#146b33" : "#b3261e") + "; }" +
        "</style></head><body><main><h1>" +
        (ok ? "Approval recorded" : "Approval not recorded") + "</h1>" +
        "<p>" + WebUtility.HtmlEncode(message) + "</p>" +
        "<p style=\"color:#4c5b73;font-size:12px\">You can close this window. The decision is in the change " +
        "audit log.</p></main></body></html>";

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        Stop();
        _listener.Close();
    }
}
