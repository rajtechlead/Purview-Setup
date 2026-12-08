using System.Text.RegularExpressions;
using System.Xml.Linq;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Infrastructure.Data;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// ARC-09 claims a clean-architecture layering with ports and adapters. These tests enforce the
/// structure rather than reviewing it: the project-reference graph, the absence of outward
/// namespace dependencies in the inner layers, and the single local adapter behind the persistence
/// ports. They say nothing about SOLID or DRY in individual methods, which stay a review concern.
/// </summary>
public class ArchitectureTests
{
    private static readonly string Root = RepositoryFacts.Root;

    private static readonly Dictionary<string, string[]> AllowedReferences = new(StringComparer.Ordinal)
    {
        ["PurviewCopilot.Domain"] = Array.Empty<string>(),
        ["PurviewCopilot.Application"] = new[] { "PurviewCopilot.Domain" },
        ["PurviewCopilot.Infrastructure"] = new[] { "PurviewCopilot.Application" },
        ["PurviewCopilot.Collaboration"] = new[] { "PurviewCopilot.Application", "PurviewCopilot.Domain" },
        ["PurviewCopilot.UI"] = new[]
        {
            "PurviewCopilot.Application", "PurviewCopilot.Collaboration", "PurviewCopilot.Infrastructure"
        },
        ["PurviewCopilot.Cli"] = new[]
        {
            "PurviewCopilot.Application", "PurviewCopilot.Infrastructure", "PurviewCopilot.Collaboration"
        },
        ["PurviewCopilot.Service"] = new[]
        {
            "PurviewCopilot.Application", "PurviewCopilot.Collaboration", "PurviewCopilot.Domain"
        }
    };

    [Fact]
    public void ProjectReferencesFollowTheLayering()
    {
        var projects = Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path)!, path => path, StringComparer.Ordinal);

        Assert.Equal(
            AllowedReferences.Keys.OrderBy(name => name, StringComparer.Ordinal),
            projects.Keys.OrderBy(name => name, StringComparer.Ordinal));

        foreach (var (name, path) in projects)
        {
            var references = XDocument.Load(path)
                .Descendants("ProjectReference")
                .Select(element => (string?)element.Attribute("Include"))
                .Where(include => include is not null)
                .Select(include => Path.GetFileNameWithoutExtension(include!.Replace('\\', '/')))
                .ToHashSet(StringComparer.Ordinal);

            Assert.True(
                references.SetEquals(AllowedReferences[name!]),
                $"{name} references [{string.Join(", ", references.OrderBy(r => r, StringComparer.Ordinal))}]; " +
                $"the layering allows [{string.Join(", ", AllowedReferences[name!])}].");
        }
    }

    [Fact]
    public void InnerLayersDoNotDependOnOuterLayers()
    {
        var forbidden = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["PurviewCopilot.Domain"] = new[] { "PurviewCopilot.Application", "PurviewCopilot.Infrastructure", "PurviewCopilot.UI", "PurviewCopilot.Collaboration" },
            ["PurviewCopilot.Application"] = new[] { "PurviewCopilot.Infrastructure", "PurviewCopilot.UI", "PurviewCopilot.Collaboration" }
        };

        foreach (var (project, namespaces) in forbidden)
        {
            var sources = Directory.EnumerateFiles(Path.Combine(Root, "src", project), "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                               !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                .ToList();

            Assert.NotEmpty(sources);
            foreach (var source in sources)
            {
                var text = File.ReadAllText(source);
                foreach (var outer in namespaces)
                {
                    Assert.False(
                        Regex.IsMatch(text, $@"\busing\s+{Regex.Escape(outer)}\b"),
                        $"{Path.GetFileName(source)} reaches outward into {outer}.");
                }
            }
        }
    }

    [Fact]
    public void ThePersistencePortsHaveOneLocalAdapter()
    {
        var ports = new[]
        {
            typeof(IAssessmentStore), typeof(IChangePlanStore), typeof(IApprovalStore), typeof(IBackupStore),
            typeof(IFindingActionStore), typeof(IAiUsageStore), typeof(ISettingsStore),
            typeof(IAuditImportStore), typeof(ITenantProfileStore), typeof(IApproverStore)
        };

        foreach (var port in ports)
        {
            Assert.True(port.IsInterface, $"{port.Name} is a port and must stay an interface.");
            Assert.True(
                typeof(SqliteStore).GetInterfaces().Contains(port),
                $"SqliteStore no longer implements {port.Name}; the local adapter and the port have diverged.");
        }
    }
}
