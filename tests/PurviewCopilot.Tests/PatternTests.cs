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
/// structural claims on this host without a tenant: one adapter satisfies every persistence port,
/// every module is used through its port, and the ports stay inside the application layer. The
/// factory's kind-to-strategy mapping is asserted by AiProviderCatalogTests, its single home.
/// </summary>
public class PatternTests
{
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
