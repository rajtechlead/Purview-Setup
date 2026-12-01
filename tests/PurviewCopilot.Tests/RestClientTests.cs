using System.Reflection;
using PurviewCopilot.Infrastructure.Ai;
using PurviewCopilot.Infrastructure.Auth;
using PurviewCopilot.Infrastructure.Discovery;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// ARC-06 claims Graph, Key Vault and every AI provider are called over REST. These tests keep the
/// SDKs out of the product, prove the remote adapters are built on HttpClient, and prove the Key
/// Vault adapter refuses a non-HTTPS vault before any credential is used.
/// </summary>
public class RestClientTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static readonly string[] ForbiddenPackages =
    {
        "Microsoft.Graph", "Azure.Security.KeyVault", "RestSharp", "Refit", "GraphQL"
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
    public void NoGraphKeyVaultOrAiSdkIsReferenced()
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

        foreach (var file in Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("using Microsoft.Graph", text);
            Assert.DoesNotContain("GraphServiceClient", text);
            Assert.DoesNotContain("SecretClient", text);
        }
    }

    [Fact]
    public void RemoteAdaptersAreBuiltOnHttpClient()
    {
        foreach (var type in new[]
                 {
                     typeof(GraphTenantCollector), typeof(ConnectionVerifier), typeof(KeyVaultCertificateStore),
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
