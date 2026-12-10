namespace PurviewCopilot.Application.Auth;

/// <summary>
/// Development-only override for the Microsoft Graph origin. It is deliberately limited to a
/// loopback HTTP(S) origin so it can point at <c>tools/MockGraphHost</c> without making a
/// production endpoint configurable. The value is scoped to the current async flow, and the
/// default is always the cloud profile's real Graph endpoint.
/// </summary>
public static class GraphEndpointOverride
{
    private const string LoopbackHost = "127.0.0.1";
    private const int DefaultPort = 5005;

    /// <summary>The loopback mock origin used when the caller gives no URL.</summary>
    public static string DefaultUrl { get; } =
        new UriBuilder(Uri.UriSchemeHttp, LoopbackHost, DefaultPort).Uri.ToString().TrimEnd('/');

    private static readonly AsyncLocal<Uri?> Current = new();

    public static Uri? BaseUrl => Current.Value;

    public static bool IsEnabled => BaseUrl is not null;

    public static void UseMock(string? baseUrl = null)
    {
        var candidate = string.IsNullOrWhiteSpace(baseUrl) ? DefaultUrl : baseUrl.Trim();
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !uri.IsLoopback ||
            uri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException(
                $"The mock Graph URL must be a loopback HTTP(S) origin such as {DefaultUrl}.");
        }

        Current.Value = new Uri(uri.GetLeftPart(UriPartial.Authority));
    }

    public static void Clear() => Current.Value = null;
}
