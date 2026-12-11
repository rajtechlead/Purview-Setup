using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Ai;
using PurviewCopilot.Application.Reporting;
using PurviewCopilot.Domain;
using PurviewCopilot.Domain.Scoring;
using PurviewCopilot.Infrastructure.Data;
using Xunit;

namespace PurviewCopilot.Tests;

public class AiAndPersistenceTests
{
    private static readonly string[] PciDssFrameworks = { "PCI-DSS 3.4" };
    private sealed class InMemoryUsage : IAiUsageStore
    {
        public List<AiUsageRecord> Records { get; } = new();

        public Task RecordAsync(AiUsageRecord record, CancellationToken cancellationToken = default)
        {
            Records.Add(record);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AiUsageRecord>> ListAsync(string? providerId = null, int take = 500, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AiUsageRecord>>(
                Records.Where(r => providerId is null || r.ProviderId == providerId).Take(take).ToList());

        public Task<AiUsageTotals> GetTotalsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AiUsageTotals(
                Records.Count,
                Records.Count(r => !r.Succeeded),
                Records.Sum(r => r.PromptTokens),
                Records.Sum(r => r.CompletionTokens),
                Records.Sum(r => r.EstimatedCostUsd),
                Records.Select(r => r.ProviderId).Distinct(StringComparer.OrdinalIgnoreCase).Count()));
    }

    private sealed class ScriptedProvider : IAiProvider
    {
        private readonly AiProviderException? _failure;

        public ScriptedProvider(string id, AiProviderException? failure = null)
        {
            Id = id;
            _failure = failure;
        }

        public string Id { get; }
        public int Calls { get; private set; }
        public AiRequest? LastRequest { get; private set; }

        public Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastRequest = request;
            if (_failure is not null) throw _failure;
            return Task.FromResult(new AiResponse("answer", Id, "model", 100, 50, 0));
        }

        public Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class Factory : IAiProviderFactory
    {
        private readonly Dictionary<string, IAiProvider> _providers;

        public Factory(params IAiProvider[] providers) => _providers = providers.ToDictionary(p => p.Id);

        public IAiProvider Create(AiProviderDescriptor descriptor) => _providers[descriptor.Id];
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    }

    private sealed class InMemorySettings : ISettingsStore
    {
        public AppSettings Settings { get; set; } = AppSettings.CreateDefault();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Settings);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Settings = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryAudit : IAuditLog
    {
        public List<AuditEntry> Entries { get; } = new();

        public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditEntry>> ReadAsync(int take = 200, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>(Entries);

        public Task<AuditChainStatus> VerifyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AuditChainStatus(true, Entries.Count, null, "ok"));
    }

    private static AiProviderDescriptor Descriptor(string id, int priority, bool local = false, bool enabled = true) =>
        new(id, id, AiProviderKind.OpenAi, "https://example.invalid/v1", "model", "KEY", local, enabled, priority, 0.001, 0.002, 8000);

    [Fact]
    public async Task Failover_MovesToNextProvider_OnQuotaFailure()
    {
        var quota = new ScriptedProvider("p1", new AiProviderException("p1", AiFailureKind.QuotaExhausted, "quota"));
        var healthy = new ScriptedProvider("p2");
        var usage = new InMemoryUsage();
        var orchestrator = new AiFailoverOrchestrator(new Factory(quota, healthy), usage, new FixedClock());

        var response = await orchestrator.CompleteAsync(
            new[] { Descriptor("p1", 1), Descriptor("p2", 2) },
            new AiRequest("system", "user"));

        Assert.Equal("p2", response.ProviderId);
        Assert.Equal(1, quota.Calls);
        Assert.Equal(1, healthy.Calls);
        Assert.Equal(2, usage.Records.Count);
        Assert.Contains(usage.Records, r => !r.Succeeded && r.ErrorCode == nameof(AiFailureKind.QuotaExhausted));
    }

    [Fact]
    public async Task Failover_AllProvidersFail_Throws()
    {
        var a = new ScriptedProvider("a", new AiProviderException("a", AiFailureKind.Unauthorized, "401"));
        var b = new ScriptedProvider("b", new AiProviderException("b", AiFailureKind.ServerError, "500"));
        var orchestrator = new AiFailoverOrchestrator(new Factory(a, b), new InMemoryUsage(), new FixedClock());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            orchestrator.CompleteAsync(new[] { Descriptor("a", 1), Descriptor("b", 2) }, new AiRequest("s", "u")));

        Assert.Contains("All AI providers failed", ex.Message);
    }

    [Fact]
    public async Task Failover_SkipsDisabledProviders()
    {
        var disabled = new ScriptedProvider("off");
        var enabled = new ScriptedProvider("on");
        var orchestrator = new AiFailoverOrchestrator(new Factory(disabled, enabled), new InMemoryUsage(), new FixedClock());

        var response = await orchestrator.CompleteAsync(
            new[] { Descriptor("off", 1, enabled: false), Descriptor("on", 2) }, new AiRequest("s", "u"));

        Assert.Equal("on", response.ProviderId);
        Assert.Equal(0, disabled.Calls);
    }

    [Fact]
    public async Task AskAsync_RequiresAdministratorReviewByDefault()
    {
        var provider = new ScriptedProvider("p");
        var settings = new InMemorySettings();
        settings.Settings.Providers = new List<AiProviderDescriptor> { Descriptor("p", 1) };
        var copilot = new CopilotService(
            new AiFailoverOrchestrator(new Factory(provider), new InMemoryUsage(), new FixedClock()),
            settings, new InMemoryAudit(), new FixedClock());

        var prepared = await copilot.PrepareAsync("Which DLP policies should be enforced first?", null);

        Assert.True(prepared.ReviewRequired);
        var refused = await Assert.ThrowsAsync<PromptReviewRequiredException>(() =>
            copilot.AskAsync("Which DLP policies should be enforced first?", null));
        Assert.True(refused.Prepared.ReviewRequired);
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public async Task AskAsync_SendsWhenAdministratorReviewIsDisabled()
    {
        var provider = new ScriptedProvider("p");
        var settings = new InMemorySettings();
        settings.Settings.RequirePromptReview = false;
        settings.Settings.Providers = new List<AiProviderDescriptor> { Descriptor("p", 1) };
        var copilot = new CopilotService(
            new AiFailoverOrchestrator(new Factory(provider), new InMemoryUsage(), new FixedClock()),
            settings, new InMemoryAudit(), new FixedClock());

        var prepared = await copilot.PrepareAsync("Which DLP policies should be enforced first?", null);
        var answer = await copilot.AskAsync("Which DLP policies should be enforced first?", null);

        Assert.False(prepared.ReviewRequired);
        Assert.Equal("answer", answer.Content);
        Assert.Equal(1, provider.Calls);
    }

    [Fact]
    public async Task CloudAiDisabled_KeepsOnlyLocalProviders()
    {
        var cloud = new ScriptedProvider("cloud");
        var local = new ScriptedProvider("local");
        var settings = new InMemorySettings();
        settings.Settings.CloudAiEnabled = false;
        settings.Settings.RequirePromptReview = false;
        settings.Settings.Providers = new List<AiProviderDescriptor>
        {
            Descriptor("cloud", 1),
            Descriptor("local", 2, local: true)
        };
        var copilot = new CopilotService(
            new AiFailoverOrchestrator(new Factory(cloud, local), new InMemoryUsage(), new FixedClock()),
            settings, new InMemoryAudit(), new FixedClock());

        var prepared = await copilot.PrepareAsync("Which DLP policies should be enforced first?", null);
        var answer = await copilot.AskAsync("Which DLP policies should be enforced first?", null);

        Assert.Equal("local", Assert.Single(prepared.Providers).Id);
        Assert.Equal("local", answer.ProviderId);
        Assert.Equal(0, cloud.Calls);
        Assert.Equal(1, local.Calls);
    }

    [Fact]
    public async Task CloudAiDisabled_WithoutLocalProvider_Throws()
    {
        var cloud = new ScriptedProvider("cloud");
        var settings = new InMemorySettings();
        settings.Settings.CloudAiEnabled = false;
        settings.Settings.Providers = new List<AiProviderDescriptor> { Descriptor("cloud", 1) };
        var copilot = new CopilotService(
            new AiFailoverOrchestrator(new Factory(cloud), new InMemoryUsage(), new FixedClock()),
            settings, new InMemoryAudit(), new FixedClock());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            copilot.PrepareAsync("Which DLP policies should be enforced first?", null));

        Assert.Contains("No local AI provider is enabled", ex.Message);
        Assert.Equal(0, cloud.Calls);
    }

    [Fact]
    public async Task OfflineMode_KeepsOnlyLocalProviders()
    {
        var cloud = new ScriptedProvider("cloud");
        var local = new ScriptedProvider("local");
        var settings = new InMemorySettings();
        settings.Settings.OfflineMode = true;
        settings.Settings.RequirePromptReview = false;
        settings.Settings.Providers = new List<AiProviderDescriptor>
        {
            Descriptor("cloud", 1),
            Descriptor("local", 2, local: true)
        };
        var copilot = new CopilotService(
            new AiFailoverOrchestrator(new Factory(cloud, local), new InMemoryUsage(), new FixedClock()),
            settings, new InMemoryAudit(), new FixedClock());

        var prepared = await copilot.PrepareAsync("Which DLP policies should be enforced first?", null);
        var answer = await copilot.AskAsync("Which DLP policies should be enforced first?", null);

        Assert.Equal("local", Assert.Single(prepared.Providers).Id);
        Assert.Equal("local", answer.ProviderId);
        Assert.Equal(0, cloud.Calls);
        Assert.Equal(1, local.Calls);
    }

    [Fact]
    public async Task OfflineMode_WithoutLocalProvider_Throws()
    {
        var cloud = new ScriptedProvider("cloud");
        var settings = new InMemorySettings();
        settings.Settings.OfflineMode = true;
        settings.Settings.Providers = new List<AiProviderDescriptor> { Descriptor("cloud", 1) };
        var copilot = new CopilotService(
            new AiFailoverOrchestrator(new Factory(cloud), new InMemoryUsage(), new FixedClock()),
            settings, new InMemoryAudit(), new FixedClock());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            copilot.PrepareAsync("Which DLP policies should be enforced first?", null));

        Assert.Contains("No local AI provider is enabled", ex.Message);
        Assert.Equal(0, cloud.Calls);
    }

    [Fact]
    public async Task OfflineAndCloudDisabled_NeverConstructsOrCallsCloudProvider()
    {
        var local = new ScriptedProvider("local");
        var settings = new InMemorySettings();
        settings.Settings.OfflineMode = true;
        settings.Settings.CloudAiEnabled = false;
        settings.Settings.RequirePromptReview = false;
        settings.Settings.Providers = new List<AiProviderDescriptor>
        {
            Descriptor("cloud", 1),
            Descriptor("local", 2, local: true)
        };
        var copilot = new CopilotService(
            new AiFailoverOrchestrator(new Factory(local), new InMemoryUsage(), new FixedClock()),
            settings, new InMemoryAudit(), new FixedClock());

        var prepared = await copilot.PrepareAsync("Which DLP policies should be enforced first?", null);
        var answer = await copilot.AskAsync("Which DLP policies should be enforced first?", null);

        Assert.Equal("local", Assert.Single(prepared.Providers).Id);
        Assert.Equal("local", answer.ProviderId);
        Assert.Equal(1, local.Calls);
    }

    [Fact]
    public async Task Failover_ComputesCostFromTokenRates()
    {
        var provider = new ScriptedProvider("p");
        var orchestrator = new AiFailoverOrchestrator(new Factory(provider), new InMemoryUsage(), new FixedClock());

        var response = await orchestrator.CompleteAsync(new[] { Descriptor("p", 1) }, new AiRequest("s", "u"));

        // 100 prompt tokens * 0.001/1k + 50 completion * 0.002/1k
        Assert.Equal(0.0002, response.EstimatedCostUsd, 6);
    }

    [WindowsFact]
    public void Sqlite_RoundTripsAssessment_ApprovalAndSettings()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-tests-" + Guid.NewGuid().ToString("N"));
        var store = new SqliteStore(directory);
        var clock = new FixedClock();

        try
        {
            var findings = new[]
            {
                new Finding("AUD-01", ModuleKey.Audit, "Audit enabled", FindingStatus.Pass, Severity.Critical, "on", "none", Array.Empty<string>())
            };
            var assessment = new AssessmentResult(
                Guid.NewGuid(), "tenant-1", clock.UtcNow, "AssessmentOnly",
                ScoringEngine.Compute(findings), findings, Array.Empty<Recommendation>(), 48);

            store.SaveAsync(assessment).GetAwaiter().GetResult();
            var loaded = ((IAssessmentStore)store).GetLatestAsync("tenant-1").GetAwaiter().GetResult();

            Assert.NotNull(loaded);
            Assert.Equal(assessment.Id, loaded!.Id);
            Assert.Single(loaded.Findings);

            var approval = new ApprovalRequest(Guid.NewGuid(), Guid.NewGuid(), ApprovalState.PendingCab, 2,
                Array.Empty<ApprovalEvent>(), clock.UtcNow, clock.UtcNow);
            store.SaveAsync(approval).GetAwaiter().GetResult();
            Assert.Equal(ApprovalState.PendingCab, store.GetByPlanAsync(approval.PlanId).GetAwaiter().GetResult()!.State);

            var settings = AppSettings.CreateDefault();
            settings.OfflineMode = true;
            store.SaveAsync(settings).GetAwaiter().GetResult();
            Assert.True(store.LoadAsync().GetAwaiter().GetResult().OfflineMode);

            store.WriteAsync(new AuditEntry(Guid.NewGuid(), clock.UtcNow, "tester", "UnitTest", "db", "ok", null))
                .GetAwaiter().GetResult();
            Assert.Contains(store.ReadAsync().GetAwaiter().GetResult(), e => e.Action == "UnitTest");

        }
        finally
        {
            store.Dispose();
            TempDirectory.Delete(directory);
        }
    }

    [Fact]
    public void HtmlReport_EscapesOrganization_AndIncludesScores()
    {
        var snapshot = Application.Demo.DemoTenant.Create();
        var findings = new[]
        {
            new Finding("DLP-01", ModuleKey.DataLossPrevention, "DLP exists", FindingStatus.Fail, Severity.Critical,
                "No policies", "Create baseline policy", PciDssFrameworks)
        };
        var assessment = new AssessmentResult(Guid.NewGuid(), snapshot.TenantId, DateTimeOffset.UtcNow,
            "AssessmentOnly", ScoringEngine.Compute(findings), findings, Array.Empty<Recommendation>(), 48);

        var html = new HtmlReportExporter().Render(new ReportContext(
            snapshot, assessment, "<script>alert(1)</script>", "tester", DateTimeOffset.UtcNow,
            FrameworkMapper.Map(findings)));

        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("DLP-01", html);
        Assert.Contains("PCI-DSS", html);
    }

    [Fact]
    public void CsvReport_QuotesFields()
    {
        var snapshot = Application.Demo.DemoTenant.Create();
        var findings = new[]
        {
            new Finding("AUD-01", ModuleKey.Audit, "Title, with comma", FindingStatus.Fail, Severity.High,
                "Evidence \"quoted\"", "Fix", Array.Empty<string>())
        };
        var assessment = new AssessmentResult(Guid.NewGuid(), snapshot.TenantId, DateTimeOffset.UtcNow,
            "AssessmentOnly", ScoringEngine.Compute(findings), findings, Array.Empty<Recommendation>(), 48);

        var csv = new CsvReportExporter().Render(new ReportContext(
            snapshot, assessment, "Org", "tester", DateTimeOffset.UtcNow, Array.Empty<FrameworkCoverage>()));

        Assert.Contains("\"Title, with comma\"", csv);
        Assert.Contains("\"\"quoted\"\"", csv);
    }

    [Fact]
    public async Task PrepareAsync_CoversRequiredTasks_AndSendsSanitizedAssessmentContext()
    {
        var provider = new ScriptedProvider("p");
        var settings = new InMemorySettings();
        settings.Settings.RequirePromptReview = false;
        settings.Settings.Providers = new List<AiProviderDescriptor> { Descriptor("p", 1) };

        var failing = new Finding("DLP-02", ModuleKey.DataLossPrevention, "DLP policy coverage",
            FindingStatus.Fail, Severity.Critical, "Owner alice@contoso.com has no policy",
            "Assign the baseline policy", Array.Empty<string>());
        var passing = new Finding("AUD-01", ModuleKey.Audit, "Audit enabled", FindingStatus.Pass,
            Severity.High, "on", "none", Array.Empty<string>());
        var findings = new[] { failing, passing };
        var assessment = new AssessmentResult(Guid.NewGuid(), "tenant-aia-01", DateTimeOffset.UtcNow,
            "AssessmentOnly", ScoringEngine.Compute(findings), findings, Array.Empty<Recommendation>(), 48);

        var copilot = new CopilotService(
            new AiFailoverOrchestrator(new Factory(provider), new InMemoryUsage(), new FixedClock()),
            settings, new InMemoryAudit(), new FixedClock());

        var prepared = await copilot.PrepareAsync("Where do we start?", assessment);
        var answer = await copilot.SendAsync(prepared);

        foreach (var task in new[]
                 {
                     "recommendations", "security/governance/compliance analysis", "troubleshooting",
                     "deployment planning", "executive summaries", "reports", "risk analysis", "remediation guidance"
                 })
        {
            Assert.Contains(task, prepared.SystemPrompt, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("Overall=", prepared.UserPrompt);
        Assert.Contains("Security=", prepared.UserPrompt);
        Assert.Contains("DLP-02", prepared.UserPrompt);
        Assert.DoesNotContain("AUD-01", prepared.UserPrompt);
        Assert.DoesNotContain("alice@contoso.com", prepared.UserPrompt);
        Assert.Contains("<<EMAIL_1>>", prepared.UserPrompt);

        Assert.NotNull(provider.LastRequest);
        Assert.Equal(prepared.SystemPrompt, provider.LastRequest!.SystemPrompt);
        Assert.Equal(prepared.UserPrompt, provider.LastRequest.UserPrompt);
        Assert.Equal("p", answer.ProviderId);
    }
}
