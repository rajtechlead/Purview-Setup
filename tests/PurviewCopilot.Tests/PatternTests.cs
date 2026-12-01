using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Demo;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Ai;
using PurviewCopilot.Infrastructure.Data;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// ARC-10 claims the code applies repository, factory and strategy patterns. These tests check the
/// three claims on this host without a tenant: one adapter satisfies every persistence port, the
/// factory returns a provider strategy for every kind, and every module is used through its port.
/// </summary>
public class PatternTests
{
    private sealed class Secrets : ISecretResolver
    {
        public string? Resolve(string keyReference) => "test-key";
    }

    private static AiProviderDescriptor Descriptor(AiProviderKind kind)
    {
        var local = kind is AiProviderKind.Ollama or AiProviderKind.LmStudio or AiProviderKind.OpenWebUi;
        return new AiProviderDescriptor(
            kind.ToString(), kind.ToString(), kind,
            local ? "http://127.0.0.1:1234/v1" : "https://example.test/v1",
            "model", "TEST_KEY", IsLocal: local, Enabled: true, Priority: 1,
            InputCostPer1KTokens: 0, OutputCostPer1KTokens: 0, MaxContextTokens: 1_000);
    }

    [Fact]
    public void OneLocalStoreSatisfiesEveryPersistencePort()
    {
        var ports = new[]
        {
            typeof(IAssessmentStore), typeof(IChangePlanStore), typeof(IApprovalStore),
            typeof(IBackupStore), typeof(IAuditLog), typeof(IFindingActionStore),
            typeof(IAiUsageStore), typeof(ISettingsStore), typeof(IAuditImportStore),
            typeof(ITenantProfileStore)
        };

        foreach (var port in ports)
        {
            Assert.True(port.IsAssignableFrom(typeof(SqliteStore)),
                $"SqliteStore does not implement the {port.Name} repository port.");
        }
    }

    [Fact]
    public void FactoryReturnsAProviderStrategyForEveryKind()
    {
        var factory = new AiProviderFactory(new HttpClient(), new Secrets());

        foreach (var kind in Enum.GetValues<AiProviderKind>())
        {
            var provider = factory.Create(Descriptor(kind));

            Assert.IsAssignableFrom<IAiProvider>(provider);
            Assert.IsAssignableFrom<AiProviderBase>(provider);
            Assert.Equal(kind.ToString(), provider.Id);
        }
    }

    [Fact]
    public async Task EveryModuleIsUsedThroughItsPort()
    {
        var registry = new ModuleRegistry();
        var snapshot = DemoTenant.Create();

        Assert.Equal(16, registry.Modules.Count);
        Assert.Equal(registry.Modules.Count, registry.Modules.Select(m => m.Key).Distinct().Count());

        foreach (var module in registry.Modules)
        {
            Assert.IsAssignableFrom<IModule>(module);

            var findings = await module.AssessAsync(snapshot);
            Assert.NotEmpty(findings);
            Assert.All(findings, finding => Assert.Equal(module.Key, finding.Module));
        }
    }

    [Fact]
    public void PortsStayInTheApplicationLayerAndAdaptersInInfrastructure()
    {
        var application = typeof(IAssessmentStore).Assembly;
        var infrastructure = typeof(SqliteStore).Assembly;

        Assert.Equal("PurviewCopilot.Application", application.GetName().Name);
        Assert.Equal("PurviewCopilot.Infrastructure", infrastructure.GetName().Name);
        Assert.Equal(application, typeof(IAiProvider).Assembly);
        Assert.Equal(infrastructure, typeof(AiProviderFactory).Assembly);

        // The inner layer must not depend on the outer one.
        Assert.DoesNotContain(application.GetReferencedAssemblies(),
            reference => reference.Name == "PurviewCopilot.Infrastructure");
        Assert.Contains(infrastructure.GetReferencedAssemblies(),
            reference => reference.Name == "PurviewCopilot.Application");
    }
}
