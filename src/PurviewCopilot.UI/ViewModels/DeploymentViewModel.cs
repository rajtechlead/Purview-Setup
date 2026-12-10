using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Approvals;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Safety;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Collaboration;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Auth;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

public sealed class SelectableRecommendation : ObservableObject
{
    private bool _isSelected;

    public SelectableRecommendation(Recommendation recommendation, bool selected)
    {
        Recommendation = recommendation;
        _isSelected = selected;
    }

    public Recommendation Recommendation { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string Id => Recommendation.Id;
    public string Title => Recommendation.Title;
    public Severity Priority => Recommendation.Priority;
    public string Effort => Recommendation.Effort;
    public string ChangeRisk => Recommendation.ChangeRisk;
}

public sealed class DeploymentViewModel : PageViewModel, IDisposable
{
    private readonly GovernanceWorkspace _workspace;
    private readonly ISettingsStore _settings;
    private readonly IClock _clock;
    private readonly ModuleRegistry _modules;
    private readonly PhasedDeploymentService _phased;
    private readonly ILiveDeploymentExecutor _liveExecutor;
    private readonly ObjectBackupService _objectBackups;
    private readonly ConnectionVerifier _verifier;
    private readonly ISharedSession? _sharedSession;
    private readonly IApproverStore? _approvers;
    private SharedPlanView? _sharedPlan;
    private SharedApprovalView? _sharedApproval;
    private string _sharedStatus = "Not published to a shared service.";
    private DeploymentPhaseDefinition _selectedPhase = DeploymentPhases.All[0];
    private PhaseExecution? _phaseExecution;
    private bool _phaseSimulated;
    private string _phaseApprover = string.Empty;
    private string _phaseApproverRole = "Change Manager";
    private bool _phaseRiskAccepted;
    private bool _phaseWhatIfAcknowledged;
    private readonly ProductionConfirmation _productionConfirmation = new();
    private string _phaseStatusText = "No phase prepared.";
    private string _phaseLog = string.Empty;
    private DeploymentMode _mode = DeploymentMode.GuidedDeployment;
    private string _actor = Environment.UserName;
    private string _approverComment = string.Empty;
    private string _status = "Select recommendations, then build a change plan.";
    private string _planSummary = string.Empty;
    private string _simulationLog = string.Empty;
    private string _approvalState = "No approval request.";
    private bool _busy;
    private bool _refreshing;
    private const string ScriptFilter = "PowerShell script (*.ps1)|*.ps1";

    private CancellationTokenSource? _planBuild;
    private readonly CancellationTokenSource _pageLifetime = new();
    private bool _brownfieldVisible;
    private string _brownfieldSummary = string.Empty;
    private string _stageCoverageSummary = "Approver coverage is not available on this page.";
    private string _stageCoverageWarning = string.Empty;
    private bool _hasStageGap;

    /// <summary>The services one deployment run needs, grouped so the constructor stays short.</summary>
    public sealed record DeploymentServices(
        PhasedDeploymentService Phased,
        ILiveDeploymentExecutor LiveExecutor,
        ObjectBackupService ObjectBackups,
        ConnectionVerifier Verifier);

    public DeploymentViewModel(
        GovernanceWorkspace workspace,
        ISettingsStore settings,
        IClock clock,
        ModuleRegistry modules,
        DeploymentServices services,
        ISharedSession? sharedSession = null,
        IApproverStore? approvers = null)
    {
        _workspace = workspace;
        _settings = settings;
        _clock = clock;
        _modules = modules;
        _phased = services.Phased;
        _liveExecutor = services.LiveExecutor;
        _objectBackups = services.ObjectBackups;
        _verifier = services.Verifier;
        _sharedSession = sharedSession;
        _approvers = approvers;

        WirePhaseCommands();
        WirePlanCommands();
        WireApprovalCommands();
        WireSharedCommands();
    }

    /// <summary>A guard that also waits while the page is busy. The condition is read on each call.</summary>
    private Func<bool> ReadyWhen(Func<bool> condition) => () => !Busy && condition();

    [MemberNotNull(
        nameof(BackupObjectsCommand),
        nameof(PreparePhaseCommand),
        nameof(ApprovePhaseCommand),
        nameof(ExecutePhaseCommand),
        nameof(RollbackPhaseCommand))]
    private void WirePhaseCommands()
    {
        BackupObjectsCommand = new AsyncRelayCommand(BackupObjectsAsync, ReadyWhen(() => Plan is not null));
        PreparePhaseCommand = new AsyncRelayCommand(PreparePhaseAsync, ReadyWhen(() => Plan is not null));
        ApprovePhaseCommand = new AsyncRelayCommand(
            ApprovePhaseAsync, ReadyWhen(() => _phaseExecution?.Status == PhaseStatus.Simulated));
        ExecutePhaseCommand = new AsyncRelayCommand(
            ExecutePhaseAsync, ReadyWhen(() => Plan is not null && _phaseExecution?.Status == PhaseStatus.Approved));
        RollbackPhaseCommand = new AsyncRelayCommand(RollbackPhaseAsync, ReadyWhen(() => _phaseExecution is not null));
    }

    [MemberNotNull(
        nameof(BuildPlanCommand),
        nameof(SimulateCommand),
        nameof(SubmitCommand),
        nameof(ExportPackageCommand),
        nameof(ExportScriptCommand),
        nameof(ExportRollbackCommand),
        nameof(ImportPackageCommand),
        nameof(ExportObjectsCommand),
        nameof(SaveIaCTemplatesCommand),
        nameof(ApplyCommand),
        nameof(ExportDecisionPackCommand))]
    private void WirePlanCommands()
    {
        BuildPlanCommand = new AsyncRelayCommand(
            BuildPlanAsync, ReadyWhen(() => DeploymentModePolicy.AllowsPlan(Mode)));
        SimulateCommand = new AsyncRelayCommand(SimulateAsync, ReadyWhen(() => Plan is not null));
        SubmitCommand = new AsyncRelayCommand(SubmitAsync, ReadyWhen(() => Plan is not null));
        ExportPackageCommand = new AsyncRelayCommand(ExportPackageAsync, ReadyWhen(() => Plan is not null));
        ExportScriptCommand = new AsyncRelayCommand(
            () => ExportTextAsync(ScriptFilter, ".ps1", _workspace.GeneratePlanScript),
            ReadyWhen(() => Plan is not null));
        ExportRollbackCommand = new AsyncRelayCommand(
            () => ExportTextAsync(ScriptFilter, ".ps1", _workspace.GenerateRollbackScript),
            ReadyWhen(() => Plan is not null));
        ImportPackageCommand = new AsyncRelayCommand(ImportPackageAsync, ReadyWhen(() => true));
        ExportObjectsCommand = new AsyncRelayCommand(ExportObjectsAsync);
        SaveIaCTemplatesCommand = new AsyncRelayCommand(SaveInfrastructureTemplatesAsync);
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, ReadyWhen(() => Plan is not null));
        ExportDecisionPackCommand = new AsyncRelayCommand(ExportDecisionPackAsync, ReadyWhen(() => Plan is not null));
    }

    [MemberNotNull(
        nameof(ApproveCommand),
        nameof(RejectCommand),
        nameof(RequestChangesCommand))]
    private void WireApprovalCommands()
    {
        ApproveCommand = new AsyncRelayCommand(
            () => DecideAsync(ApprovalDecision.Approve), ReadyWhen(() => Approval is not null));
        RejectCommand = new AsyncRelayCommand(
            () => DecideAsync(ApprovalDecision.Reject), ReadyWhen(() => Approval is not null));
        RequestChangesCommand = new AsyncRelayCommand(
            () => DecideAsync(ApprovalDecision.RequestChanges), ReadyWhen(() => Approval is not null));
    }

    [MemberNotNull(
        nameof(PublishSharedPlanCommand),
        nameof(StartSharedApprovalCommand),
        nameof(LoadSharedApprovalCommand),
        nameof(ApproveSharedCommand),
        nameof(RejectSharedCommand),
        nameof(RequestSharedChangesCommand))]
    private void WireSharedCommands()
    {
        PublishSharedPlanCommand = new AsyncRelayCommand(
            PublishSharedPlanAsync, ReadyWhen(() => SharedEnabled && Plan is not null));
        StartSharedApprovalCommand = new AsyncRelayCommand(
            StartSharedApprovalAsync, ReadyWhen(() => SharedEnabled && SharedPlan is not null));
        LoadSharedApprovalCommand = new AsyncRelayCommand(
            LoadSharedApprovalAsync, ReadyWhen(() => SharedEnabled && SharedPlan is not null));
        ApproveSharedCommand = new AsyncRelayCommand(
            () => DecideSharedAsync(ApprovalDecision.Approve), ReadyWhen(() => SharedEnabled && SharedApproval is not null));
        RejectSharedCommand = new AsyncRelayCommand(
            () => DecideSharedAsync(ApprovalDecision.Reject), ReadyWhen(() => SharedEnabled && SharedApproval is not null));
        RequestSharedChangesCommand = new AsyncRelayCommand(
            () => DecideSharedAsync(ApprovalDecision.RequestChanges),
            ReadyWhen(() => SharedEnabled && SharedApproval is not null));
    }

    public override string Title => "Deployment";
    public override string Subtitle => "Review, simulate, approve and apply — with a rollback package for every plan.";

    public ObservableCollection<SelectableRecommendation> Candidates { get; } = new();
    public ObservableCollection<ConfigurationDebt> BrownfieldDebt { get; } = new();

    public bool BrownfieldVisible
    {
        get => _brownfieldVisible;
        private set => SetProperty(ref _brownfieldVisible, value);
    }

    public string BrownfieldSummary
    {
        get => _brownfieldSummary;
        private set => SetProperty(ref _brownfieldSummary, value);
    }

    public IReadOnlyList<DeploymentMode> Modes { get; } = Enum.GetValues<DeploymentMode>();
    public IReadOnlyList<DeploymentPhaseDefinition> PhaseDefinitions => DeploymentPhases.All;
    public IReadOnlyList<string> ApproverRoles => SeparationOfDuties.RecommendedApproverRoles;
    public bool LiveExecutionEnabled
    {
        get => _liveExecutor.LiveExecutionEnabled;
        set
        {
            _liveExecutor.SetLiveExecutionEnabled(value);
            Raise(nameof(LiveExecutionEnabled));
        }
    }

    public DeploymentPhaseDefinition SelectedPhase
    {
        get => _selectedPhase;
        set => SetProperty(ref _selectedPhase, value);
    }

    public PhaseExecution? PhaseExecution { get => _phaseExecution; private set => SetProperty(ref _phaseExecution, value); }
    public string PhaseApprover { get => _phaseApprover; set => SetProperty(ref _phaseApprover, value); }
    public string PhaseApproverRole { get => _phaseApproverRole; set => SetProperty(ref _phaseApproverRole, value); }
    public bool PhaseRiskAccepted { get => _phaseRiskAccepted; set => SetProperty(ref _phaseRiskAccepted, value); }
    public bool PhaseWhatIfAcknowledged { get => _phaseWhatIfAcknowledged; set => SetProperty(ref _phaseWhatIfAcknowledged, value); }
    public bool PhaseProductionConfirmed
    {
        get => _productionConfirmation.IsConfirmed;
        set
        {
            if (value) _productionConfirmation.Confirm();
            else _productionConfirmation.Reset();
            Raise();
        }
    }
    public string PhaseStatusText { get => _phaseStatusText; private set => SetProperty(ref _phaseStatusText, value); }
    public string PhaseLog { get => _phaseLog; private set => SetProperty(ref _phaseLog, value); }

    public DeploymentMode Mode
    {
        get => _mode;
        set
        {
            if (SetProperty(ref _mode, value))
            {
                // A plan build already running belongs to the previous mode; cancel it so a
                // slower build cannot finish last and put its plan and status on the page.
                _planBuild?.Cancel();

                if (!_refreshing && Plan is not null && Plan.Mode != value) ClearPlan();

                ApplyModePreselection();
                (BuildPlanCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();

                if (!_refreshing && DeploymentModePolicy.RequiresAutomaticPlan(value) &&
                    Candidates.Count > 0 && Plan is null)
                {
                    _ = BuildPlanAsync();
                }
            }
        }
    }
    public string Actor { get => _actor; set => SetProperty(ref _actor, value); }
    public string ApproverComment { get => _approverComment; set => SetProperty(ref _approverComment, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string PlanSummary { get => _planSummary; private set => SetProperty(ref _planSummary, value); }
    public string SimulationLog { get => _simulationLog; private set => SetProperty(ref _simulationLog, value); }
    public string ApprovalState { get => _approvalState; private set => SetProperty(ref _approvalState, value); }
    public bool Busy { get => _busy; private set => SetProperty(ref _busy, value); }
    public ChangePlan? Plan { get; private set; }
    public ApprovalRequest? Approval { get; private set; }
    public bool SharedEnabled => _sharedSession is not null;
    public string SharedTenant => _sharedSession?.TenantId ?? string.Empty;
    public SharedPlanView? SharedPlan { get => _sharedPlan; private set => SetProperty(ref _sharedPlan, value); }
    public SharedApprovalView? SharedApproval { get => _sharedApproval; private set => SetProperty(ref _sharedApproval, value); }
    public string SharedStatus { get => _sharedStatus; private set => SetProperty(ref _sharedStatus, value); }

    /// <summary>
    /// The same uncovered-stage warning the Approvers page shows. A plan stops at a stage that no
    /// accepted approver covers, so the gap is visible before the plan is applied or mailed.
    /// </summary>
    public string StageCoverageSummary
    {
        get => _stageCoverageSummary;
        private set => SetProperty(ref _stageCoverageSummary, value);
    }

    public string StageCoverageWarning
    {
        get => _stageCoverageWarning;
        private set => SetProperty(ref _stageCoverageWarning, value);
    }

    public bool HasStageGap
    {
        get => _hasStageGap;
        private set => SetProperty(ref _hasStageGap, value);
    }

    public ICommand PreparePhaseCommand { get; private set; }
    public ICommand ApprovePhaseCommand { get; private set; }
    public ICommand ExecutePhaseCommand { get; private set; }
    public ICommand RollbackPhaseCommand { get; private set; }
    public ICommand BackupObjectsCommand { get; private set; }
    public ICommand BuildPlanCommand { get; private set; }
    public ICommand SimulateCommand { get; private set; }
    public ICommand SubmitCommand { get; private set; }
    public ICommand ApproveCommand { get; private set; }
    public ICommand RejectCommand { get; private set; }
    public ICommand RequestChangesCommand { get; private set; }
    public ICommand ExportPackageCommand { get; private set; }
    public ICommand ExportScriptCommand { get; private set; }
    public ICommand ExportRollbackCommand { get; private set; }
    public ICommand ImportPackageCommand { get; private set; }
    public ICommand ExportObjectsCommand { get; private set; }
    public ICommand SaveIaCTemplatesCommand { get; private set; }
    public ICommand ApplyCommand { get; private set; }
    public ICommand ExportDecisionPackCommand { get; private set; }
    public ICommand PublishSharedPlanCommand { get; private set; }
    public ICommand StartSharedApprovalCommand { get; private set; }
    public ICommand LoadSharedApprovalCommand { get; private set; }
    public ICommand ApproveSharedCommand { get; private set; }
    public ICommand RejectSharedCommand { get; private set; }
    public ICommand RequestSharedChangesCommand { get; private set; }

    public override async Task RefreshAsync()
    {
        _refreshing = true;
        try
        {
            // Load before touching the candidate list, so a failed read leaves the previous state
            // intact instead of a half-rebuilt page.
            var settings = await _settings.LoadAsync(_pageLifetime.Token).ConfigureAwait(true);
            await RefreshStageCoverageAsync(settings).ConfigureAwait(true);

            var assessment = _workspace.Assessment;
            Candidates.Clear();
            Mode = settings.DefaultMode;

            if (Plan is not null && !IsPlanCurrent(Plan))
            {
                ClearPlan();
            }

            if (assessment is null)
            {
                Status = "Run an assessment first — deployment is driven by its recommendations.";
                return;
            }

            foreach (var recommendation in assessment.Recommendations.Take(80))
            {
                Candidates.Add(new SelectableRecommendation(recommendation, false));
            }

            ApplyModePreselection();
        }
        finally
        {
            // Always release the guard: a failed load must not disable automatic plan building
            // for the rest of the session.
            _refreshing = false;
        }
    }

    private async Task RefreshStageCoverageAsync(AppSettings settings)
    {
        if (_approvers is null)
        {
            StageCoverageSummary = "Approver coverage is not available on this page.";
            StageCoverageWarning = string.Empty;
            HasStageGap = false;
            return;
        }

        var tenantId = _workspace.Tenant?.TenantId ?? settings.Auth.TenantId;

        try
        {
            var invitations = string.IsNullOrWhiteSpace(tenantId)
                ? Array.Empty<ApproverInvitation>()
                : await _approvers.ListInvitationsAsync(tenantId, _pageLifetime.Token).ConfigureAwait(true);

            var coverage = StageCoverage.Of(invitations
                .Where(i => i.Status is ApproverStatus.Accepted or ApproverStatus.Verified)
                .Select(i => i.Role));

            StageCoverageSummary = coverage.Summary;
            StageCoverageWarning = coverage.Warning;
            HasStageGap = !coverage.IsComplete;
        }
        catch (Exception ex)
        {
            StageCoverageSummary = $"Approver coverage could not be read: {ex.Message}";
            StageCoverageWarning = string.Empty;
            HasStageGap = false;
        }
    }

    private void ApplyModePreselection()
    {
        var tenant = _workspace.Tenant;
        var greenfield = Mode == DeploymentMode.Greenfield && tenant is not null && GreenfieldBaseline.IsGreenfield(tenant);
        RefreshBrownfield(tenant);

        foreach (var candidate in Candidates)
        {
            candidate.IsSelected = DeploymentModePolicy.Preselect(
                Mode, candidate.Recommendation.Id, candidate.Priority, greenfield);
        }

        if (Candidates.Count == 0)
        {
            return;
        }

        Status = DeploymentModePolicy.Describe(Mode, greenfield);
    }

    private void RefreshBrownfield(TenantSnapshot? tenant)
    {
        BrownfieldDebt.Clear();

        if (Mode != DeploymentMode.Brownfield)
        {
            BrownfieldVisible = false;
            BrownfieldSummary = string.Empty;
            return;
        }

        if (tenant is null)
        {
            BrownfieldVisible = true;
            BrownfieldSummary = "Collect a tenant first; debt is read from its configuration.";
            return;
        }

        var analysis = BrownfieldAssessmentBuilder.Build(tenant);
        foreach (var debt in analysis.Debt)
        {
            BrownfieldDebt.Add(debt);
        }

        BrownfieldVisible = true;
        BrownfieldSummary = analysis.IsBrownfield
            ? $"{analysis.ConfiguredAreas.Count} configured area(s), {analysis.Debt.Count} debt item(s) across {analysis.Waves.Count} incremental wave(s)."
            : "No Purview configuration found — use the Greenfield mode for a first-run baseline instead.";
    }

    private async Task ExportDecisionPackAsync()
    {
        if (Plan is null) return;

        var dialog = new SaveFileDialog
        {
            Filter = "Markdown (*.md)|*.md",
            FileName = $"pgc-decision-pack-{Plan.Id:N}.md"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            await _workspace.ExportDecisionPackAsync(Plan, dialog.FileName, Actor, cancellationToken: _pageLifetime.Token).ConfigureAwait(true);
            Status = $"Decision pack exported to {dialog.FileName}. It records options, owners, acceptance and rollback limits.";
        }
        catch (Exception ex)
        {
            Status = $"Decision pack export failed: {ex.Message}";
        }
    }

    private async Task BackupObjectsAsync()
    {
        if (Plan is null) return;
        var tenant = _workspace.Tenant;
        if (tenant is null)
        {
            PhaseStatusText = "Run an assessment first so the backup has tenant context.";
            return;
        }

        Busy = true;
        try
        {
            var settings = await _settings.LoadAsync(_pageLifetime.Token).ConfigureAwait(true);
            var backup = await _objectBackups.CaptureAsync(tenant, Plan, settings.Auth, Actor, _pageLifetime.Token).ConfigureAwait(true);
            PhaseStatusText = $"Object backup {backup.Id} captured: labels, label policies, auto-label rules, DLP, retention and compliance tags.";
        }
        catch (Exception ex)
        {
            PhaseStatusText = $"Object backup failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshPhaseCommands();
        }
    }

    private void RefreshPhaseCommands()
    {
        foreach (var command in new[] { PreparePhaseCommand, ApprovePhaseCommand, ExecutePhaseCommand, RollbackPhaseCommand, BackupObjectsCommand })
        {
            (command as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    private async Task PreparePhaseAsync()
    {
        if (Plan is null) return;
        var tenant = _workspace.Tenant;
        if (tenant is null)
        {
            PhaseStatusText = "Run an assessment first so the phase has a snapshot and backup source.";
            return;
        }

        Busy = true;
        try
        {
            var execution = _phased.Prepare(Plan, SelectedPhase.Phase, Actor);
            var (updated, result) = await _phased.SimulateAndBackupAsync(Plan, execution, tenant, Actor, _pageLifetime.Token).ConfigureAwait(true);

            PhaseExecution = updated;
            _phaseSimulated = result.Succeeded;
            PhaseLog = string.Join(Environment.NewLine, updated.Log);
            PhaseStatusText = result.Summary;
        }
        catch (Exception ex)
        {
            PhaseStatusText = $"Phase preparation failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshPhaseCommands();
        }
    }

    private async Task ApprovePhaseAsync()
    {
        if (_phaseExecution is null) return;

        Busy = true;
        try
        {
            PhaseExecution = await _phased.ApproveAsync(_phaseExecution, Actor, PhaseApprover, PhaseApproverRole, _pageLifetime.Token).ConfigureAwait(true);
            PhaseLog = string.Join(Environment.NewLine, PhaseExecution.Log);
            PhaseStatusText = $"Phase approved by {PhaseApprover} ({PhaseApproverRole}).";
        }
        catch (Exception ex)
        {
            PhaseStatusText = $"Approval failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshPhaseCommands();
        }
    }

    private async Task ExecutePhaseAsync()
    {
        if (Plan is null || _phaseExecution is null) return;

        var tenant = _workspace.Tenant;
        if (tenant is null)
        {
            PhaseStatusText = "No tenant snapshot is available.";
            return;
        }

        Busy = true;
        try
        {
            var settings = await _settings.LoadAsync(_pageLifetime.Token).ConfigureAwait(true);

            var use = DisclaimerPolicy.Evaluate(
                settings.Disclaimer, settings.Environment, _productionConfirmation.IsConfirmed, Actor,
                DateTimeOffset.UtcNow);
            if (!use.Allowed)
            {
                PhaseStatusText = $"Execution blocked. {use.Summary}";
                return;
            }

            var (verified, message) = await _verifier.VerifyAsync(settings.Auth, _pageLifetime.Token).ConfigureAwait(true);

            // Re-read the tenant immediately before execution. A change since simulation makes the
            // approval stale, so the operator must simulate, back up and approve again.
            var fresh = await _workspace.CollectAsync(settings.Auth, _pageLifetime.Token).ConfigureAwait(true);
            var drift = DeploymentDriftRecheck.Evaluate(tenant, fresh);

            if (!drift.Cleared)
            {
                PhaseStatusText = $"Execution blocked. {drift.Summary} Simulate, back up and approve again.";
                return;
            }

            var authorization = new DeploymentAuthorization(
                _phaseSimulated,
                _phaseExecution.Status == PhaseStatus.Approved,
                true,
                true,
                verified,
                verified,
                PhaseRiskAccepted || Plan.DestructiveOperationCount == 0,
                PhaseWhatIfAcknowledged,
                DriftRecheckPerformed: true,
                CurrentFingerprint: drift.CurrentFingerprint,
                Disclaimer: settings.Disclaimer,
                Actor: Actor,
                EvaluatedAtUtc: _clock.UtcNow,
                Environment: settings.Environment,
                ProductionConfirmed: _productionConfirmation);

            var result = await _liveExecutor.ExecuteAsync(Plan, _phaseExecution, settings.Auth, tenant, authorization, _pageLifetime.Token)
                .ConfigureAwait(true);

            PhaseExecution = await _phased.RecordExecutionAsync(_phaseExecution, result, Actor, _pageLifetime.Token).ConfigureAwait(true);

            if (result.Succeeded)
            {
                var before = tenant;
                await _workspace.AssessAsync(settings.Auth, settings.DefaultMode, _pageLifetime.Token).ConfigureAwait(true);
                var report = DeploymentValidation.Validate(Plan, before, _workspace.Tenant!, _modules.Modules);
                PhaseExecution = await _phased.RecordValidationAsync(PhaseExecution, report, Actor, _pageLifetime.Token).ConfigureAwait(true);
                PhaseStatusText = $"{result.Summary} {report.Summary}";
            }
            else
            {
                PhaseStatusText = $"{result.Summary} Authentication: {message}";
            }

            PhaseLog = string.Join(Environment.NewLine, PhaseExecution.Log);
        }
        catch (Exception ex)
        {
            PhaseStatusText = $"Execution failed: {ex.Message}";
        }
        finally
        {
            PhaseProductionConfirmed = false;
            Busy = false;
            RefreshPhaseCommands();
        }
    }

    private async Task RollbackPhaseAsync()
    {
        if (_phaseExecution is null || Plan is null) return;

        Busy = true;
        try
        {
            var backup = await _workspace.GetLatestBackupAsync(_pageLifetime.Token).ConfigureAwait(true);
            if (backup is null)
            {
                PhaseStatusText = "No backup is available; rollback is blocked.";
                return;
            }

            var rehearsal = RestoreRehearsal.Rehearse(
                backup, Plan, RestoreRehearsal.InitialStateFromBackup(backup, Plan));
            PhaseExecution = _phased.MarkRolledBack(_phaseExecution, backup);
            var log = new List<string>(PhaseExecution.Log)
            {
                $"Rollback rehearsal: {rehearsal.Summary}"
            };
            log.AddRange(rehearsal.Steps);
            log.AddRange(rehearsal.Errors.Select(error => $"Rehearsal error: {error}"));
            PhaseLog = string.Join(Environment.NewLine, log);
            PhaseStatusText = rehearsal.Rehearsed
                ? "Phase marked rolled back. The reversal was rehearsed in memory; export and run the rollback script, then re-assess to confirm the restored state."
                : $"Phase marked rolled back, but the rehearsal did not prove restoration: {string.Join(" ", rehearsal.Errors)} Export and run the rollback script, then re-assess.";
        }
        catch (Exception ex)
        {
            PhaseStatusText = $"Rollback failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshPhaseCommands();
        }
    }

    private async Task BuildPlanAsync()
    {
        var mode = Mode;

        if (!DeploymentModePolicy.AllowsPlan(mode))
        {
            Status = DeploymentModePolicy.Describe(mode, greenfield: false);
            return;
        }

        var selected = Candidates.Where(c => c.IsSelected).Select(c => c.Recommendation).ToList();
        if (selected.Count == 0)
        {
            Status = "Select at least one recommendation.";
            return;
        }

        // Starting a newer build cancels the one already running; only the newest build may
        // set the plan and clear Busy.
        var build = new CancellationTokenSource();
        var previous = _planBuild;
        _planBuild = build;
        if (previous is not null)
        {
            await previous.CancelAsync().ConfigureAwait(true);
        }

        Busy = true;
        try
        {
            var plan = await _workspace.CreatePlanAsync(selected, mode, Actor, build.Token).ConfigureAwait(true);
            if (build.IsCancellationRequested) return;
            if (!IsPlanCurrent(plan))
            {
                Status = "Plan discarded because the active assessment or mode changed while it was being built.";
                return;
            }

            SetPlan(plan);
            Status = $"Change plan {plan.Id:N} created with {plan.Operations.Count} operation(s) and a pre-change backup.";
        }
        catch (OperationCanceledException) when (build.IsCancellationRequested)
        {
            // A superseded plan build is expected; the newer build reports its own status.
        }
        catch (OperationCanceledException ex)
        {
            Status = $"Plan creation stopped: {ex.Message}";
        }
        catch (Exception ex)
        {
            if (!build.IsCancellationRequested) Status = $"Plan creation failed: {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_planBuild, build))
            {
                _planBuild = null;
                Busy = false;
                RefreshPlanCommands();
            }

            build.Dispose();
        }
    }

    /// <summary>Stops the page's work when the shell drops the view model.</summary>
    public void Dispose()
    {
        _planBuild?.Dispose();
        _pageLifetime.Dispose();
    }

    private bool IsPlanCurrent(ChangePlan plan)
    {
        var assessment = _workspace.Assessment;
        return assessment is not null &&
               plan.TenantId == assessment.TenantId &&
               plan.CreatedUtc >= assessment.RunUtc &&
               plan.Mode == Mode;
    }

    /// <summary>
    /// Drops a plan that no longer matches the active tenant, assessment or mode, so its
    /// simulate, approve and apply commands cannot operate on stale context.
    /// </summary>
    private void ClearPlan()
    {
        Plan = null;
        PlanSummary = string.Empty;
        SimulationLog = string.Empty;
        Approval = null;
        ApprovalState = "No approval request.";
        SharedPlan = null;
        SharedApproval = null;
        SharedStatus = SharedEnabled ? "Not published to a shared service." : string.Empty;
        PhaseExecution = null;
        PhaseStatusText = "No phase prepared.";
        PhaseLog = string.Empty;
        RefreshPlanCommands();
    }

    private void SetPlan(ChangePlan plan)
    {
        Plan = plan;

        var impact = plan.Impact;
        PlanSummary =
            $"{impact.ExecutiveSummary}\n\n" +
            $"Technical: {impact.TechnicalSummary}\n\n" +
            $"Business: {impact.BusinessImpact}\n\n" +
            $"User: {impact.UserImpact}\n\n" +
            $"Security: {impact.SecurityImpact}\n\n" +
            $"Compliance: {impact.ComplianceImpact}\n\n" +
            $"Licensing: {impact.LicensingImpact}\n\n" +
            $"Rollback: {string.Join(" ", impact.RollbackSteps)}";

        Approval = null;
        ApprovalState = "Plan ready. Simulation and approval are required before apply.";
        SharedPlan = null;
        SharedApproval = null;
        SharedStatus = SharedEnabled ? "Not published to a shared service." : string.Empty;
    }

    private void RefreshPlanCommands()
    {
        foreach (var command in new[] { SimulateCommand, SubmitCommand, ExportPackageCommand, ExportScriptCommand, ExportRollbackCommand, ApplyCommand })
        {
            (command as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }

        RefreshSharedCommands();
        RefreshPhaseCommands();
    }

    private void RefreshSharedCommands()
    {
        foreach (var command in new[]
                 {
                     PublishSharedPlanCommand, StartSharedApprovalCommand, LoadSharedApprovalCommand,
                     ApproveSharedCommand, RejectSharedCommand, RequestSharedChangesCommand
                 })
        {
            (command as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    private async Task ExportPackageAsync()
    {
        if (Plan is null) return;

        var dialog = new SaveFileDialog
        {
            Filter = "Configuration package (*.json)|*.json",
            FileName = $"pgc-plan-{Plan.Id:N}.json"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            await File.WriteAllTextAsync(dialog.FileName, _workspace.ExportPlanJson(Plan), _pageLifetime.Token)
                .ConfigureAwait(true);
            Status = $"Configuration package exported to {dialog.FileName}.";
        }
        catch (Exception ex)
        {
            Status = $"Export failed: {ex.Message}";
        }
    }

    private async Task ExportTextAsync(string filter, string extension, Func<ChangePlan, string> render)
    {
        if (Plan is null) return;

        var dialog = new SaveFileDialog
        {
            Filter = filter,
            FileName = $"pgc-plan-{Plan.Id:N}{extension}"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            await File.WriteAllTextAsync(dialog.FileName, render(Plan), _pageLifetime.Token).ConfigureAwait(true);
            Status = $"Exported to {dialog.FileName}. Review it before execution.";
        }
        catch (Exception ex)
        {
            Status = $"Export failed: {ex.Message}";
        }
    }

    private async Task ExportObjectsAsync()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "PowerShell script (*.ps1)|*.ps1",
            FileName = "purview-export-existing.ps1"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            await File.WriteAllTextAsync(dialog.FileName, ConfigurationExportScript.Script, _pageLifetime.Token)
                .ConfigureAwait(true);
            Status = $"Saved {dialog.FileName}. It only reads existing labels, DLP and retention objects into JSON.";
        }
        catch (Exception ex)
        {
            Status = $"Export script failed: {ex.Message}";
        }
    }

    private async Task SaveInfrastructureTemplatesAsync()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "ARM template (*.json)|*.json",
            FileName = "purview-infrastructure.json"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var directory = Path.GetDirectoryName(dialog.FileName) ?? ".";
            var baseName = Path.GetFileNameWithoutExtension(dialog.FileName);
            var armPath = Path.Combine(directory, baseName + ".json");
            var bicepPath = Path.Combine(directory, baseName + ".bicep");
            var terraformPath = Path.Combine(directory, baseName + ".tf");

            await File.WriteAllTextAsync(armPath, InfrastructureTemplates.Arm, _pageLifetime.Token).ConfigureAwait(true);
            await File.WriteAllTextAsync(bicepPath, InfrastructureTemplates.Bicep, _pageLifetime.Token).ConfigureAwait(true);
            await File.WriteAllTextAsync(terraformPath, InfrastructureTemplates.Terraform, _pageLifetime.Token)
                .ConfigureAwait(true);

            Status = $"Saved {armPath}, {bicepPath} and {terraformPath}. They cover the Purview account only; compliance objects use the JSON/PowerShell export.";
        }
        catch (Exception ex)
        {
            Status = $"Template export failed: {ex.Message}";
        }
    }

    private async Task ImportPackageAsync()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Configuration package (*.json)|*.json|All files|*.*"
        };

        if (dialog.ShowDialog() != true) return;

        Busy = true;
        try
        {
            var json = await File.ReadAllTextAsync(dialog.FileName, _pageLifetime.Token).ConfigureAwait(true);
            SetPlan(_workspace.ImportPlan(json));
            Status = $"Imported plan with {Plan!.Operations.Count} operation(s). Simulation and approval are required again.";
        }
        catch (Exception ex)
        {
            Status = $"Import failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshPlanCommands();
        }
    }

    private async Task ApplyAsync()
    {
        if (Plan is null) return;

        Busy = true;
        try
        {
            var result = await _workspace.ApplyAsync(Plan, _pageLifetime.Token).ConfigureAwait(true);
            SimulationLog = string.Join(Environment.NewLine, result.Log);
            Status = result.Summary;
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task SimulateAsync()
    {
        if (Plan is null) return;

        Busy = true;
        try
        {
            var result = await _workspace.SimulateAsync(Plan, _pageLifetime.Token).ConfigureAwait(true);
            SimulationLog = string.Join(Environment.NewLine, result.Log);
            Status = result.Summary;
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task PublishSharedPlanAsync()
    {
        if (Plan is null || _sharedSession is null) return;

        Busy = true;
        try
        {
            SharedPlan = await _sharedSession.PublishPlanAsync(Plan, _pageLifetime.Token).ConfigureAwait(true);
            SharedApproval = null;
            SharedStatus =
                $"Published plan {SharedPlan.Id:N} to {SharedPlan.TenantId} · {SharedPlan.OperationCount} operation(s), state {SharedPlan.State}.";
        }
        catch (Exception ex)
        {
            SharedStatus = $"Shared plan publish failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshSharedCommands();
        }
    }

    private async Task StartSharedApprovalAsync()
    {
        if (Plan is null || _sharedSession is null) return;

        Busy = true;
        try
        {
            SharedApproval = await _sharedSession.StartApprovalAsync(Plan.Id, ApproverComment, _pageLifetime.Token).ConfigureAwait(true);
            SharedStatus = $"Shared approval started for plan {Plan.Id:N} · state {SharedApproval.State}.";
            ApproverComment = string.Empty;
        }
        catch (Exception ex)
        {
            SharedStatus = $"Shared approval start failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshSharedCommands();
        }
    }

    private async Task LoadSharedApprovalAsync()
    {
        if (Plan is null || _sharedSession is null) return;

        Busy = true;
        try
        {
            SharedApproval = await _sharedSession.GetApprovalAsync(Plan.Id, _pageLifetime.Token).ConfigureAwait(true);
            SharedStatus = SharedApproval is null
                ? $"No shared approval exists for plan {Plan.Id:N}."
                : $"Shared approval loaded · state {SharedApproval.State}, {SharedApproval.HistoryCount} decision(s).";
        }
        catch (Exception ex)
        {
            SharedStatus = $"Shared approval load failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshSharedCommands();
        }
    }

    private async Task DecideSharedAsync(ApprovalDecision decision)
    {
        if (Plan is null || _sharedSession is null || SharedApproval is null) return;

        Busy = true;
        try
        {
            SharedApproval = await _sharedSession.DecideAsync(
                Plan.Id, decision, ApproverComment, SharedApproval.ConcurrencyStamp, _pageLifetime.Token).ConfigureAwait(true);
            SharedStatus = decision == ApprovalDecision.Approve
                ? $"Shared approval recorded · state {SharedApproval.State}."
                : $"Shared decision {decision} recorded · state {SharedApproval.State}.";
            ApproverComment = string.Empty;
        }
        catch (Exception ex)
        {
            SharedStatus = $"Shared approval decision failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshSharedCommands();
        }
    }

    private async Task SubmitAsync()
    {
        if (Plan is null) return;

        Busy = true;
        try
        {
            Approval = await _workspace.StartApprovalAsync(Plan, Actor, _pageLifetime.Token).ConfigureAwait(true);
            ApprovalState = $"Submitted · stage {ApprovalWorkflow.CurrentStage(Approval)} (state {Approval.State}).";
            Status = "Approval request submitted to the Security stage.";
        }
        catch (Exception ex)
        {
            Status = $"Submission failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task DecideAsync(ApprovalDecision decision)
    {
        if (Approval is null) return;

        Busy = true;
        try
        {
            Approval = await _workspace.DecideAsync(Approval, decision, Actor, ApproverComment, _pageLifetime.Token).ConfigureAwait(true);
            ApprovalState = decision == ApprovalDecision.Approve
                ? $"State {Approval.State} · next stage {ApprovalWorkflow.CurrentStage(Approval)}."
                : $"State {Approval.State}.";
            Status = decision == ApprovalDecision.Approve
                ? "Approval recorded. Continue through Compliance and CAB before applying."
                : $"Decision recorded: {decision}.";
            ApproverComment = string.Empty;
        }
        catch (Exception ex)
        {
            Status = $"Decision failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }
}
