using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Approvals;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Demo;
using PurviewCopilot.Application.Licensing;
using PurviewCopilot.Application.Monitoring;
using PurviewCopilot.Application.Offline;
using PurviewCopilot.Application.Reporting;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Workspace;

/// <summary>
/// Use-case facade for the UI. Holds session state only in memory; all durable state is written
/// through ports so the same logic works in tests and in a headless CLI.
/// </summary>
public sealed class GovernanceWorkspace
{
    private readonly ITenantCollector _collector;
    private readonly AssessmentService _assessmentService;
    private readonly ChangePlanBuilder _planBuilder;
    private readonly BackupService _backups;
    private readonly IAssessmentStore _assessmentStore;
    private readonly ITenantProfileStore _tenantProfileStore;
    private readonly IChangePlanStore _planStore;
    private readonly IApprovalStore _approvalStore;
    private readonly IReportExporter[] _exporters;
    private readonly ISettingsStore _settings;
    private readonly IChangeExecutor _executor;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;
    private readonly OfflineSetupService _offlineSetup;

    private readonly SemaphoreSlim _assessmentGate = new(1, 1);
    private int _tenantGeneration;
    private int _assessmentVersion;
    private TenantSnapshot? _lastCollected;
    private TenantSnapshot? _baseline;

    public GovernanceWorkspace(
        ITenantCollector collector,
        AssessmentService assessmentService,
        ChangePlanBuilder planBuilder,
        BackupService backups,
        IAssessmentStore assessmentStore,
        ITenantProfileStore tenantProfileStore,
        IChangePlanStore planStore,
        IApprovalStore approvalStore,
        IEnumerable<IReportExporter> exporters,
        ISettingsStore settings,
        IChangeExecutor executor,
        IAuditLog audit,
        IClock clock,
        OfflineSetupService? offlineSetup = null)
    {
        _collector = collector;
        _assessmentService = assessmentService;
        _planBuilder = planBuilder;
        _backups = backups;
        _assessmentStore = assessmentStore;
        _tenantProfileStore = tenantProfileStore;
        _planStore = planStore;
        _approvalStore = approvalStore;
        _exporters = exporters.ToArray();
        _settings = settings;
        _executor = executor;
        _audit = audit;
        _clock = clock;
        _offlineSetup = offlineSetup ?? new OfflineSetupService(assessmentService, planBuilder, clock);
    }

    public TenantSnapshot? Tenant => _lastCollected;

    public Task<ConfigurationBackup?> GetLatestBackupAsync(CancellationToken cancellationToken = default) =>
        _backups.LatestAsync(_lastCollected?.TenantId ?? ActiveProfile?.TenantId ?? string.Empty, cancellationToken);
    public AssessmentResult? Assessment { get; private set; }
    public IReadOnlyList<FrameworkCoverage> Frameworks =>
        Assessment is null ? Array.Empty<FrameworkCoverage>() : FrameworkMapper.Map(Assessment.Findings);

    public IReadOnlyList<LicenseInsight> LicenseInsights =>
        _lastCollected is null ? Array.Empty<LicenseInsight>() : LicenseOptimizer.Analyze(_lastCollected);

    public IReadOnlyList<LicenseInsight> AnalyzeLicenses(IReadOnlyDictionary<string, double>? monthlyPrices) =>
        _lastCollected is null ? Array.Empty<LicenseInsight>() : LicenseOptimizer.Analyze(_lastCollected, monthlyPrices);

    public IReadOnlyList<DriftItem> Drift =>
        _baseline is null || _lastCollected is null
            ? Array.Empty<DriftItem>()
            : DriftDetector.Compare(_baseline, _lastCollected);

    /// <summary>Most recent stored assessments for the current tenant, newest first.</summary>
    public IReadOnlyList<AssessmentResult> History { get; private set; } = Array.Empty<AssessmentResult>();

    /// <summary>Customer tenants managed from this workstation, ordered by display name.</summary>
    public IReadOnlyList<TenantProfile> TenantProfiles { get; private set; } = Array.Empty<TenantProfile>();

    public TenantProfile? ActiveProfile { get; private set; }

    public async Task<IReadOnlyList<TenantProfile>> LoadTenantProfilesAsync(CancellationToken cancellationToken = default)
    {
        var profiles = await _tenantProfileStore.ListAsync(cancellationToken).ConfigureAwait(false);
        TenantProfiles = profiles
            .Where(p => TenantAccessPolicy.CanAccess(p, Environment.UserName))
            .ToList();
        return TenantProfiles;
    }

    /// <summary>Saves the current connection as a customer tenant; credentials stay tenant-scoped.</summary>
    public Task<TenantProfile> SaveTenantAsync(
        string displayName,
        AuthConfiguration auth,
        string actor,
        CancellationToken cancellationToken = default) =>
        SaveTenantAsync(displayName, auth, actor, null, cancellationToken);

    public async Task<TenantProfile> SaveTenantAsync(
        string displayName,
        AuthConfiguration auth,
        string actor,
        IReadOnlyList<TenantAccess>? access,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(auth.TenantId))
            throw new InvalidOperationException("A tenant id is required before saving a customer tenant.");

        if (string.IsNullOrWhiteSpace(auth.ClientId))
            throw new InvalidOperationException("An application (client) id is required before saving a customer tenant.");

        var existing = TenantProfiles.FirstOrDefault(p => p.TenantId == auth.TenantId.Trim()) ??
                       (await _tenantProfileStore.ListAsync(cancellationToken).ConfigureAwait(false))
                       .FirstOrDefault(p => p.TenantId == auth.TenantId.Trim());

        if (existing is not null && !TenantAccessPolicy.CanManage(existing, actor))
            throw new InvalidOperationException("Only an Application Administrator of this customer tenant can change it.");

        var profile = new TenantProfile(
            auth.TenantId.Trim(),
            string.IsNullOrWhiteSpace(displayName) ? auth.TenantId.Trim() : displayName.Trim(),
            auth,
            _clock.UtcNow,
            existing?.Owner ?? actor,
            TenantAccessPolicy.Normalize(access ?? existing?.Access, actor));

        await _tenantProfileStore.SaveAsync(profile, cancellationToken).ConfigureAwait(false);

        await _audit.WriteAsync(new AuditEntry(
            Guid.NewGuid(), _clock.UtcNow, actor, "TenantProfileSaved", profile.TenantId,
            $"DisplayName={profile.DisplayName}; Mode={profile.Auth.Mode}", null), cancellationToken).ConfigureAwait(false);

        await LoadTenantProfilesAsync(cancellationToken).ConfigureAwait(false);
        return profile;
    }

    /// <summary>
    /// Makes a customer tenant active by writing its credentials into settings, then clears the
    /// in-memory assessment so one tenant's evidence can never be shown under another.
    /// </summary>
    public async Task ActivateTenantAsync(
        TenantProfile profile,
        string actor,
        CancellationToken cancellationToken = default)
    {
        if (!TenantAccessPolicy.CanOperate(profile, actor))
            throw new InvalidOperationException("This role cannot activate a customer tenant; Operator or higher is required.");

        await _assessmentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var settings = await _settings.LoadAsync(cancellationToken).ConfigureAwait(false);
            settings.Auth = profile.Auth;
            await _settings.SaveAsync(settings, cancellationToken).ConfigureAwait(false);

            ActiveProfile = profile;
            _lastCollected = null;
            _baseline = null;
            Assessment = null;
            History = Array.Empty<AssessmentResult>();
            _assessmentVersion++;

            await _audit.WriteAsync(new AuditEntry(
                Guid.NewGuid(), _clock.UtcNow, actor, "TenantActivated", profile.TenantId,
                $"DisplayName={profile.DisplayName}", null), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Invalidate both work already running and work queued behind this activation. The
            // bump is before the release, so nothing can observe the old tenant after the switch.
            _tenantGeneration++;
            _assessmentGate.Release();
        }
    }

    public async Task<IReadOnlyList<PortfolioRow>> BuildPortfolioAsync(CancellationToken cancellationToken = default)
    {
        if (TenantProfiles.Count == 0)
        {
            await LoadTenantProfilesAsync(cancellationToken).ConfigureAwait(false);
        }

        return await TenantPortfolio.BuildAsync(TenantProfiles, _assessmentStore, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AssessmentResult>> RefreshHistoryAsync(
        string tenantId,
        int take = 20,
        CancellationToken cancellationToken = default)
    {
        History = await _assessmentStore.ListAsync(tenantId, take, cancellationToken).ConfigureAwait(false);
        return History;
    }

    /// <summary>Read-only collection with no assessment saved, used for the pre-execution drift recheck.</summary>
    public Task<TenantSnapshot> CollectAsync(AuthConfiguration auth, CancellationToken cancellationToken = default) =>
        _collector.CollectAsync(auth, cancellationToken);

    public async Task<AssessmentResult> AssessAsync(
        AuthConfiguration auth,
        DeploymentMode mode,
        CancellationToken cancellationToken = default)
    {
        var generation = _tenantGeneration;

        // Check the starting tenant, then release the gate before the long Graph read. Tenant
        // activation can then switch and invalidate this run without waiting on the collection.
        await _assessmentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureCurrentTenant(generation);
        }
        finally
        {
            _assessmentGate.Release();
        }

        var snapshot = await _collector.CollectAsync(auth, cancellationToken).ConfigureAwait(false);
        EnsureCurrentTenant(generation);

        var assessment = await _assessmentService.EvaluateAsync(snapshot, mode, cancellationToken).ConfigureAwait(false);
        EnsureCurrentTenant(generation);

        // Persist and commit only if the tenant is still current. Activation uses the same gate,
        // so the store write cannot land after a switch has invalidated this run.
        await _assessmentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureCurrentTenant(generation);
            await _assessmentService.PersistAsync(assessment, cancellationToken).ConfigureAwait(false);

            if (_lastCollected is not null)
            {
                _baseline = _lastCollected;
            }

            _lastCollected = snapshot;
            Assessment = assessment;
            _assessmentVersion++;
            await RefreshHistoryAsync(snapshot.TenantId, cancellationToken: cancellationToken).ConfigureAwait(false);
            return assessment;
        }
        finally
        {
            _assessmentGate.Release();
        }
    }

    public async Task<AssessmentResult> AssessSampleAsync(CancellationToken cancellationToken = default)
    {
        var generation = _tenantGeneration;
        await _assessmentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureCurrentTenant(generation);
            var snapshot = DemoTenant.Create();
            var assessment = await _assessmentService.RunAsync(snapshot, DeploymentMode.AssessmentOnly, cancellationToken)
                .ConfigureAwait(false);
            EnsureCurrentTenant(generation);

            _lastCollected = snapshot;
            Assessment = assessment;
            _assessmentVersion++;
            await RefreshHistoryAsync(snapshot.TenantId, cancellationToken: cancellationToken).ConfigureAwait(false);
            return assessment;
        }
        finally
        {
            _assessmentGate.Release();
        }
    }

    private void EnsureCurrentTenant(int generation)
    {
        if (generation != _tenantGeneration)
            throw new OperationCanceledException("The active tenant changed while this operation was running.");
    }

    private void EnsureCurrentAssessment(int version)
    {
        if (version != _assessmentVersion)
            throw new OperationCanceledException("The assessment changed while the change plan was being built.");
    }

    /// <summary>
    /// Runs a built-in synthetic scenario entirely locally: deterministic assessment, generated
    /// plan and checklist. No collector, network or credential is touched, and the result is marked
    /// synthetic in the audit trail.
    /// </summary>
    public async Task<OfflineSetupResult> RunOfflineSetupAsync(
        OfflineScenario scenario,
        string actor = "offline-operator",
        CancellationToken cancellationToken = default)
    {
        var generation = _tenantGeneration;
        var result = await _offlineSetup
            .RunAsync(scenario, actor, persistAssessment: false, cancellationToken)
            .ConfigureAwait(false);

        await _assessmentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureCurrentTenant(generation);
            await _assessmentService.PersistAsync(result.Assessment, cancellationToken).ConfigureAwait(false);
            _baseline = null;
            _lastCollected = scenario.Snapshot;
            Assessment = result.Assessment;
            _assessmentVersion++;
            await RefreshHistoryAsync(scenario.Snapshot.TenantId, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _assessmentGate.Release();
        }

        await _audit.WriteAsync(new AuditEntry(
            Guid.NewGuid(), _clock.UtcNow, actor, "OfflineScenarioAssessed", scenario.Id,
            $"Synthetic=True; Path={scenario.Path}; Plan={result.Plan?.Id}; Operations={result.Plan?.Operations.Count ?? 0}",
            null), cancellationToken).ConfigureAwait(false);

        return result;
    }

    public async Task<ChangePlan> CreatePlanAsync(
        IReadOnlyList<Recommendation> recommendations,
        DeploymentMode mode,
        string actor,
        CancellationToken cancellationToken = default)
    {
        // Capture the snapshot and the assessment version under the gate, then release it for the
        // long backup capture so a tenant activation is not blocked behind the backup. The
        // generation check covers a tenant switch; the version check covers a newer assessment
        // that commits for the same tenant while this plan is still being built, which would make
        // the plan describe stale evidence.
        var generation = _tenantGeneration;
        TenantSnapshot snapshot;
        ChangePlan plan;
        int assessmentVersion;

        await _assessmentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureCurrentTenant(generation);
            snapshot = _lastCollected ??
                throw new InvalidOperationException("Run an assessment before creating a change plan.");
            assessmentVersion = _assessmentVersion;

            plan = _planBuilder.Build(snapshot, mode, recommendations, actor);
            EnsureCurrentTenant(generation);
        }
        finally
        {
            _assessmentGate.Release();
        }

        await _backups.CaptureAsync(snapshot, plan, actor, cancellationToken).ConfigureAwait(false);
        EnsureCurrentTenant(generation);
        EnsureCurrentAssessment(assessmentVersion);

        await _assessmentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureCurrentTenant(generation);

            // The generation and assessment checks share the write boundary activation and the
            // assessment commit use, so the plan is saved only against the assessment it was
            // built from.
            EnsureCurrentAssessment(assessmentVersion);
            await _planStore.SaveAsync(plan, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _assessmentGate.Release();
        }

        await _audit.WriteAsync(new AuditEntry(
            Guid.NewGuid(), _clock.UtcNow, actor, "ChangePlanCreated", plan.Id.ToString(),
            $"Operations={plan.Operations.Count}; Destructive={plan.DestructiveOperationCount}", null), cancellationToken)
            .ConfigureAwait(false);

        return plan;
    }

    public async Task<ApprovalRequest> StartApprovalAsync(ChangePlan plan, string actor, CancellationToken cancellationToken = default)
    {
        var request = ApprovalWorkflow.Start(plan.Id, _clock);
        request = ApprovalWorkflow.Submit(request, actor, _clock, ChangePlanHasher.Compute(plan));
        await _approvalStore.SaveAsync(request, cancellationToken).ConfigureAwait(false);
        return request;
    }

    public async Task<ApprovalRequest> DecideAsync(
        ApprovalRequest request,
        ApprovalDecision decision,
        string actor,
        string comment,
        CancellationToken cancellationToken = default)
    {
        // Re-read the stored plan so a decision is always checked against the current content.
        var plan = await _planStore.GetAsync(request.PlanId, cancellationToken).ConfigureAwait(false);
        if (plan is null && !string.IsNullOrEmpty(request.PlanHash))
        {
            throw new InvalidOperationException("The change plan could not be loaded for approval validation.");
        }

        var currentHash = plan is null ? null : ChangePlanHasher.Compute(plan);
        var settings = await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        var updated = ApprovalWorkflow.Decide(
            request, decision, actor, comment, _clock, currentHash, settings.ApprovalPolicy);
        await _approvalStore.SaveAsync(updated, cancellationToken).ConfigureAwait(false);

        await _audit.WriteAsync(new AuditEntry(
            Guid.NewGuid(), _clock.UtcNow, actor, $"Approval{decision}", request.PlanId.ToString(),
            $"Stage={ApprovalWorkflow.CurrentStage(request)}; NewState={updated.State}", null), cancellationToken)
            .ConfigureAwait(false);

        await _planStore.UpdateStateAsync(updated.PlanId, updated.State.ToString(), cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public Task<ExecutionResult> SimulateAsync(ChangePlan plan, CancellationToken cancellationToken = default) =>
        _executor.SimulateAsync(plan, cancellationToken);

    public Task<ExecutionResult> ApplyAsync(ChangePlan plan, CancellationToken cancellationToken = default) =>
        _executor.ApplyAsync(plan, cancellationToken);

    /// <summary>Configuration-as-code export: a portable JSON package for the plan.</summary>
    public string ExportPlanJson(ChangePlan plan) => ConfigurationPackage.Export(plan, _clock.UtcNow);

    /// <summary>Configuration-as-code export: executable PowerShell for the plan.</summary>
    public string GeneratePlanScript(ChangePlan plan) => _executor.GenerateScript(plan);

    /// <summary>Configuration-as-code export: reversal script with destructive steps commented out.</summary>
    public string GenerateRollbackScript(ChangePlan plan) => _executor.GenerateRollbackScript(plan);

    /// <summary>Configuration-as-code import. Returns a new plan that must be simulated and approved again.</summary>
    public ChangePlan ImportPlan(string json) => ConfigurationPackage.Import(json, _clock.UtcNow);

    /// <summary>Assesses existing configuration for debt and incremental remediation waves.</summary>
    public BrownfieldAssessment BuildBrownfieldAssessment()
    {
        if (_lastCollected is null)
            throw new InvalidOperationException("Collect or load a tenant before assessing brownfield debt.");

        return BrownfieldAssessmentBuilder.Build(_lastCollected);
    }

    /// <summary>Builds the pre-change decision pack for a plan from the latest assessment.</summary>
    public DecisionPack BuildDecisionPack(ChangePlan plan, IReadOnlyDictionary<string, decimal>? licencePrices = null)
    {
        if (Assessment is null)
            throw new InvalidOperationException("Run an assessment before building a decision pack.");

        return DecisionPackBuilder.Build(plan, Assessment.Recommendations, licencePrices);
    }

    /// <summary>Exports the decision pack as Markdown and records the export in the audit trail.</summary>
    public async Task<string> ExportDecisionPackAsync(
        ChangePlan plan,
        string path,
        string generatedBy,
        IReadOnlyDictionary<string, decimal>? licencePrices = null,
        CancellationToken cancellationToken = default)
    {
        var markdown = DecisionPackRenderer.RenderMarkdown(BuildDecisionPack(plan, licencePrices));

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        await File.WriteAllTextAsync(path, markdown, cancellationToken).ConfigureAwait(false);

        await _audit.WriteAsync(new AuditEntry(
            Guid.NewGuid(), _clock.UtcNow, generatedBy, "DecisionPackExported", path,
            $"Plan={plan.Id}; Bytes={new FileInfo(path).Length}", null), cancellationToken).ConfigureAwait(false);

        return path;
    }

    public string RenderReport(ReportFormat format, string organization, string generatedBy, ReportType type = ReportType.Full)
    {
        EnsureReportReady();

        var exporter = _exporters.FirstOrDefault(e => e.Format == format)
                       ?? throw new NotSupportedException($"No exporter registered for {format}.");

        return exporter.Render(new ReportContext(
            _lastCollected!,
            Assessment!,
            organization,
            generatedBy,
            _clock.UtcNow,
            Frameworks,
            type));
    }

    public byte[] RenderReportBytes(ReportFormat format, string organization, string generatedBy, ReportType type = ReportType.Full)
    {
        EnsureReportReady();

        var exporter = _exporters.FirstOrDefault(e => e.Format == format)
                       ?? throw new NotSupportedException($"No exporter registered for {format}.");

        return exporter.RenderBytes(new ReportContext(
            _lastCollected!,
            Assessment!,
            organization,
            generatedBy,
            _clock.UtcNow,
            Frameworks,
            type));
    }

    private void EnsureReportReady()
    {
        if (Assessment is null || _lastCollected is null)
            throw new InvalidOperationException("Run an assessment before generating a report.");
    }

    public async Task<string> ExportReportAsync(
        ReportFormat format,
        string path,
        string organization,
        string generatedBy,
        ReportType type = ReportType.Full,
        CancellationToken cancellationToken = default)
    {
        var bytes = RenderReportBytes(format, organization, generatedBy, type);

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);

        await _audit.WriteAsync(new AuditEntry(
            Guid.NewGuid(), _clock.UtcNow, generatedBy, "ReportExported", path,
            $"Format={format}; Bytes={new FileInfo(path).Length}", null), cancellationToken).ConfigureAwait(false);

        return path;
    }

    public Task<AppSettings> LoadSettingsAsync(CancellationToken cancellationToken = default) =>
        _settings.LoadAsync(cancellationToken);
}
