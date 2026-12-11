using System.Net;
using System.Text;
using Azure.Core;
using PurviewCopilot.Infrastructure.Auth;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// AUT-04 offline contract proof: the Key Vault adapter's request shape, secret handling and
/// failure behaviour are exercised against an in-memory HTTP handler and credential. No vault,
/// Azure subscription or network call is involved; a real vault round trip remains a live task.
/// </summary>
public class KeyVaultCertificateStoreTests
{
    private static readonly string[] VaultScope = { "https://vault.azure.net/.default" };
    private const string VaultUri = "https://purview-test.vault.azure.net/";

    private sealed class StubCredential : TokenCredential
    {
        public int Calls { get; private set; }

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal(VaultScope, requestContext.Scopes);
            return new AccessToken("test-token", DateTimeOffset.MaxValue);
        }

        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new(GetToken(requestContext, cancellationToken));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _response;

        public StubHandler(HttpStatusCode status = HttpStatusCode.OK, string response = "{\"value\":\"cGZ4\"}")
        {
            _status = status;
            _response = response;
        }

        public HttpRequestMessage? Request { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            RequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_response, Encoding.UTF8, "application/json")
            };
        }
    }

    private static KeyVaultCertificateStore Store(StubHandler handler, TokenCredential? credential = null) =>
        new(VaultUri, new HttpClient(handler), credential ?? new StubCredential());

    [Fact]
    public void Constructor_RejectsAnythingButAnAbsoluteHttpsUri()
    {
        Assert.Throws<ArgumentException>(() => new KeyVaultCertificateStore("http://vault.example"));
        Assert.Throws<ArgumentException>(() => new KeyVaultCertificateStore("vault.example"));
        Assert.Throws<ArgumentException>(() => new KeyVaultCertificateStore(string.Empty));
    }

    [Fact]
    public async Task Download_ReadsTheSecretWithABearerToken()
    {
        var handler = new StubHandler();
        var credential = new StubCredential();

        var value = await Store(handler, credential).DownloadPfxBase64Async("automation-cert");

        Assert.Equal("cGZ4", value);
        Assert.Equal(1, credential.Calls);
        Assert.Equal(HttpMethod.Get, handler.Request!.Method);
        Assert.Equal(
            "https://purview-test.vault.azure.net/secrets/automation-cert?api-version=7.4",
            handler.Request.RequestUri!.OriginalString);
        Assert.Equal("Bearer", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal("test-token", handler.Request.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task Download_ReturnsNullWhenTheSecretDoesNotExist()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound, "{}");

        Assert.Null(await Store(handler).DownloadPfxBase64Async("missing-cert"));
    }

    [Fact]
    public async Task Download_SurfacesADeniedVaultAsAFailure()
    {
        var handler = new StubHandler(HttpStatusCode.Forbidden, "{}");

        await Assert.ThrowsAsync<HttpRequestException>(
            () => Store(handler).DownloadPfxBase64Async("automation-cert"));
    }

    [Fact]
    public async Task Upload_PutsTheBase64ValueToTheSecret()
    {
        var handler = new StubHandler();

        await Store(handler).UploadPfxBase64Async("automation-cert", "cGZ4");

        Assert.Equal(HttpMethod.Put, handler.Request!.Method);
        Assert.Equal(
            "https://purview-test.vault.azure.net/secrets/automation-cert?api-version=7.4",
            handler.Request.RequestUri!.OriginalString);
        Assert.Equal("{\"value\":\"cGZ4\"}", handler.RequestBody);
    }

    [Fact]
    public async Task SecretNamesAreEscapedBeforeTheyReachThePath()
    {
        var handler = new StubHandler();

        await Store(handler).DownloadPfxBase64Async("team/a b");

        Assert.Contains("secrets/team%2Fa%20b?", handler.Request!.RequestUri!.OriginalString);
    }
}
