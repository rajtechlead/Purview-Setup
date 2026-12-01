using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Ai;
using PurviewCopilot.Infrastructure.Auth;
using Xunit;

namespace PurviewCopilot.Tests;

public class TransportSecurityTests
{
    private sealed class Secrets : ISecretResolver
    {
        public string? Resolve(string keyReference) => string.IsNullOrWhiteSpace(keyReference) ? null : "test-key";
    }

    private static AiProviderDescriptor Descriptor(
        string id, string endpoint, bool local, string keyReference) =>
        new(id, id, AiProviderKind.Custom, endpoint, "model", keyReference,
            IsLocal: local, Enabled: true, Priority: 1,
            InputCostPer1KTokens: 0, OutputCostPer1KTokens: 0, MaxContextTokens: 1_000);

    [Fact]
    public void MicrosoftCloudEndpoints_AllUseHttps()
    {
        foreach (var cloud in Enum.GetValues<CloudEnvironment>())
        {
            var profile = CloudProfiles.For(cloud);

            Assert.Equal(Uri.UriSchemeHttps, profile.AuthorityHost.Scheme);
            AssertHttps(profile.GraphBaseUrl);
            AssertHttps(profile.GraphBetaUrl);
            AssertHttps(profile.GraphScope);

            if (profile.ComplianceConnectionUri is not null) AssertHttps(profile.ComplianceConnectionUri);
            if (profile.ComplianceAuthorizationUri is not null) AssertHttps(profile.ComplianceAuthorizationUri);
        }
    }

    [Fact]
    public void KeyVault_RejectsPlainHttpEndpoint()
    {
        Assert.Throws<ArgumentException>(() => new KeyVaultCertificateStore("http://vault.example.test"));
    }

    [Fact]
    public void AiProviders_RequireHttpsExceptForLoopbackLocalModels()
    {
        var factory = new AiProviderFactory(new HttpClient(), new Secrets());

        Assert.Throws<InvalidOperationException>(() =>
            factory.Create(Descriptor("cloud", "http://api.example.test/v1", local: false, "API_KEY")));
        Assert.Throws<InvalidOperationException>(() =>
            factory.Create(Descriptor("remote-local", "http://192.168.1.20:11434", local: true, string.Empty)));

        Assert.IsType<OpenAiCompatibleProvider>(
            factory.Create(Descriptor("local", "http://localhost:11434", local: true, string.Empty)));
    }

    private static void AssertHttps(string value) =>
        Assert.Equal(Uri.UriSchemeHttps, new Uri(value).Scheme);
}
