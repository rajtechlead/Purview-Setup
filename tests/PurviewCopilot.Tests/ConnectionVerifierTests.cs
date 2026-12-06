using System.Net;
using System.Text;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Auth;
using Xunit;

namespace PurviewCopilot.Tests;

public class ConnectionVerifierTests
{
    [Fact]
    public async Task VerifyAsync_ReadsOrganizationAndReturnsDisplayName()
    {
        using var handler = new StubHandler(
            HttpStatusCode.OK,
            "{\"value\":[{\"id\":\"tenant-0001\",\"displayName\":\"Contoso Sovereign\"}]}");
        using var http = new HttpClient(handler);
        var verifier = new ConnectionVerifier(new StubTokenSource("mock-token"), http);

        var (ok, message) = await verifier.VerifyAsync(Auth(CloudEnvironment.Dod));

        Assert.True(ok);
        Assert.Equal("Connected to Contoso Sovereign. Token and Graph permissions validated.", message);
        Assert.Equal(
            "https://dod-graph.microsoft.us/v1.0/organization?$select=id,displayName",
            handler.LastRequestUri);
        Assert.Equal("Bearer mock-token", handler.LastAuthorization);
    }

    [Fact]
    public async Task VerifyAsync_ReportsMissingOrganizationPermissionClearly()
    {
        using var handler = new StubHandler(
            HttpStatusCode.Forbidden,
            "{\"error\":{\"code\":\"Authorization_RequestDenied\",\"message\":\"Insufficient privileges.\"}}");
        using var http = new HttpClient(handler);
        var verifier = new ConnectionVerifier(new StubTokenSource("mock-token"), http);

        var (ok, message) = await verifier.VerifyAsync(Auth(CloudEnvironment.Commercial));

        Assert.False(ok);
        Assert.Equal(
            "Token acquired, but Graph returned 403. Confirm Organization.Read.All consent.",
            message);
    }

    private static AuthConfiguration Auth(CloudEnvironment cloud) => new(
        AuthMode.Certificate,
        "11111111-1111-1111-1111-111111111111",
        "22222222-2222-2222-2222-222222222222",
        "mock-thumbprint",
        null,
        null,
        cloud);

    private sealed class StubTokenSource : IGraphTokenSource
    {
        private readonly string _token;

        public StubTokenSource(string token) => _token = token;

        public Task<string> GetGraphTokenAsync(AuthConfiguration auth, CancellationToken cancellationToken = default) =>
            Task.FromResult(_token);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        public StubHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public string? LastRequestUri { get; private set; }
        public string? LastAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri?.ToString();
            LastAuthorization = request.Headers.Authorization?.ToString();

            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            });
        }
    }
}
