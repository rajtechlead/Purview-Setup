using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class GraphEndpointOverrideTests
{
    [Fact]
    public void DefaultProfilesKeepTheirProductionEndpoints()
    {
        GraphEndpointOverride.Clear();

        var commercial = CloudProfiles.For(CloudEnvironment.Commercial);
        var gccHigh = CloudProfiles.For(CloudEnvironment.GccHigh);

        Assert.Equal("https://graph.microsoft.com/v1.0", commercial.GraphBaseUrl);
        Assert.Equal("https://graph.microsoft.com/beta", commercial.GraphBetaUrl);
        Assert.Equal("https://graph.microsoft.us/v1.0", gccHigh.GraphBaseUrl);
        Assert.False(GraphEndpointOverride.IsEnabled);
    }

    [Fact]
    public void LoopbackOverrideRewritesBothGraphVersionsForEveryCloud()
    {
        GraphEndpointOverride.UseMock("http://127.0.0.1:5005/");
        try
        {
            foreach (var cloud in Enum.GetValues<CloudEnvironment>())
            {
                var profile = CloudProfiles.For(cloud);

                Assert.Equal("http://127.0.0.1:5005/v1.0", profile.GraphBaseUrl);
                Assert.Equal("http://127.0.0.1:5005/beta", profile.GraphBetaUrl);
                Assert.Equal("https://graph.microsoft.com/.default", CloudProfiles.For(CloudEnvironment.Commercial).GraphScope);
            }
        }
        finally
        {
            GraphEndpointOverride.Clear();
        }
    }

    [Theory]
    [InlineData("https://graph.microsoft.com")]
    [InlineData("http://127.0.0.1:5005/v1.0")]
    [InlineData("http://127.0.0.1:5005?x=1")]
    public void NonLoopbackOrNonOriginUrlsAreRejected(string url)
    {
        GraphEndpointOverride.Clear();

        Assert.Throws<ArgumentException>(() => GraphEndpointOverride.UseMock(url));
        Assert.False(GraphEndpointOverride.IsEnabled);
    }
}
