using System.Reflection;
using PurviewCopilot.Infrastructure.Ai;
using PurviewCopilot.Infrastructure.Auth;
using PurviewCopilot.Infrastructure.Discovery;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// D-11 adopts the Microsoft Graph SDK for tenant discovery; D-17 keeps ARC-06's REST rule for
/// Key Vault and AI providers and permits Microsoft.Graph only for Graph discovery. These tests
/// allow only that SDK, prove the remote adapters are built on HttpClient, and prove the Key Vault
/// adapter refuses a non-HTTPS vault before any credential is used.
/// </summary>
public class RestClientTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static readonly string[] ForbiddenPackages =
    {
        "Azure.Security.KeyVault", "RestSharp", "Refit", "GraphQL"
    };

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static bool TakesHttpClient(Type type) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .Any(constructor => constructor.GetParameters().Any(p => p.ParameterType == typeof(HttpClient)));

    [Fact]
    public void OnlyTheGraphSdkIsReferenced()
    {
        var projects = Directory.GetFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories);

        foreach (var project in projects)
        {
            var text = File.ReadAllText(project);
            foreach (var line in text.Split('\n').Where(l => l.Contains("PackageReference", StringComparison.Ordinal)))
            {
                foreach (var package in ForbiddenPackages)
                {
                    Assert.DoesNotContain($"\"{package}", line, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        var infrastructure = File.ReadAllText(Path.Combine(Root, "src", "PurviewCopilot.Infrastructure", "PurviewCopilot.Infrastructure.csproj"));
        Assert.Contains("Microsoft.Graph", infrastructure, StringComparison.Ordinal);

        var sdkCollector = File.ReadAllText(Path.Combine(Root, "src", "PurviewCopilot.Infrastructure", "Discovery", "GraphSdkTenantCollector.cs"));
        Assert.Contains("GraphServiceClient", sdkCollector, StringComparison.Ordinal);

        foreach (var file in Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("using Azure.Security.KeyVault", text);
            Assert.DoesNotContain("SecretClient", text);
            Assert.DoesNotContain("using RestSharp", text);
            Assert.DoesNotContain("using Refit", text);
        }
    }

    [Fact]
    public void RemoteAdaptersAreBuiltOnHttpClient()
    {
        foreach (var type in new[]
                 {
                     typeof(GraphTenantCollector), typeof(GraphSdkTenantCollector), typeof(ConnectionVerifier), typeof(KeyVaultCertificateStore),
                     typeof(AiProviderFactory), typeof(OpenAiCompatibleProvider), typeof(AnthropicProvider),
                     typeof(GeminiProvider)
                 })
        {
            Assert.True(TakesHttpClient(type), $"{type.Name} does not accept an HttpClient.");
            Assert.Equal("PurviewCopilot.Infrastructure", type.Assembly.GetName().Name);
        }
    }

    [Fact]
    public void KeyVaultRejectsAnythingButHttps()
    {
        using var http = new HttpClient();

        Assert.Throws<ArgumentException>(() => new KeyVaultCertificateStore("http://vault.example.test", http));
        Assert.Throws<ArgumentException>(() => new KeyVaultCertificateStore("vault.example.test", http));
        Assert.Throws<ArgumentException>(() => new KeyVaultCertificateStore("", http));
    }
}
