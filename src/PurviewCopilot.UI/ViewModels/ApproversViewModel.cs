using System.Collections.ObjectModel;
using System.Windows.Input;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Approvals;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Approvals;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

/// <summary>
/// Invites approvers from the connected tenant, sends the approval mail through the registered
/// application, and shows the approval or denial that comes back by link or by reply. The workflow,
/// the tokens and the mail bodies live in the Application layer; this page only drives them.
/// </summary>
public sealed class ApproversViewModel : PageViewModel, IDisposable
{
    private readonly GovernanceWorkspace _workspace;
    private readonly IChangePlanStore _plans;
    private readonly ISettingsStore _settingsStore;
    private readonly ITenantUserDirectory _directory;
    private readonly IApprovalMailer _mailer;
    private readonly IApprovalInbox _inbox;
    private readonly IApprovalStore? _approvals;
    private readonly ApproverWorkflow _workflow;
    private readonly IClock _clock;

    private AppSettings _settings = new();
    private ApprovalLinkListener? _listener;
    private TenantUser? _selectedUser;
    private string _selectedRole = SeparationOfDuties.RecommendedApproverRoles[0];
    private ChangePlan? _plan;
    private ApprovalRequest? _planApproval;
    private string _status = "Connect a tenant, then load its users to invite approvers.";
    private string _listenerStatus = "Local approval listener stopped.";
    private string _invitationToken = string.Empty;
    private bool _attachPlan = true;
    private bool _busy;

    /// <summary>The collaboration services the approval page uses.</summary>
    public sealed record ApprovalCollaboration(
        ITenantUserDirectory Directory,
        IApprovalMailer Mailer,
        IApprovalInbox Inbox,
        ApproverWorkflow Workflow,
        IApprovalStore? Approvals = null);

    public ApproversViewModel(
        GovernanceWorkspace workspace,
        IChangePlanStore plans,
        ISettingsStore settingsStore,
        IClock clock,
        ApprovalCollaboration collaboration)
    {
        _workspace = workspace;
        _plans = plans;
        _settingsStore = settingsStore;
        _clock = clock;
        _directory = collaboration.Directory;
        _mailer = collaboration.Mailer;
        _inbox = collaboration.Inbox;
        _workflow = collaboration.Workflow;
        _approvals = collaboration.Approvals;

        LoadUsersCommand = new AsyncRelayCommand(LoadUsersAsync, () => !Busy);
        InviteCommand = new AsyncRelayCommand(InviteAsync, () => !Busy && SelectedUser is not null);
        AcceptInvitationCommand = new AsyncRelayCommand(AcceptInvitationAsync, () => !Busy);
        VerifyCommand = new AsyncRelayCommand(VerifyAsync, parameter => parameter is ApproverInvitation);
        SendRequestCommand = new AsyncRelayCommand(SendRequestAsync, () => !Busy && _plan is not null && VerifiedApprovers().Count > 0);
        CheckRepliesCommand = new AsyncRelayCommand(CheckRepliesAsync, () => !Busy);
        StartListenerCommand = new RelayCommand(StartListener, () => !Busy);
        StopListenerCommand = new RelayCommand(StopListener, () => _listener?.IsRunning is true);
        RefreshSettingsCommand = new AsyncRelayCommand(LoadSettingsAsync);
    }

    public override string Title => "Approvers";
    public override string Subtitle =>
        "Invite tenant users as approvers, mail them the change summary and plan, and track their approval or denial.";

    public ObservableCollection<TenantUser> Candidates { get; } = new();
    public ObservableCollection<ApproverInvitation> Invitations { get; } = new();
    public ObservableCollection<ApproverDecisionRecord> Decisions { get; } = new();

    public static IReadOnlyList<string> Roles => SeparationOfDuties.RecommendedApproverRoles;

    public bool Busy { get => _busy; private set => SetProperty(ref _busy, value); }

    public TenantUser? SelectedUser
    {
        get => _selectedUser;
        set
        {
            if (SetProperty(ref _selectedUser, value)) RaiseCommandStates();
        }
    }

    public string SelectedRole
    {
        get => _selectedRole;
        set => SetProperty(ref _selectedRole, value);
    }

    public string InvitationToken
    {
        get => _invitationToken;
        set => SetProperty(ref _invitationToken, value);
    }

    public bool AttachPlan
    {
        get => _attachPlan;
        set => SetProperty(ref _attachPlan, value);
    }

    public string MailboxUpn
    {
        get => _settings.ApprovalMailboxUpn ?? string.Empty;
        set
        {
            if (string.Equals(_settings.ApprovalMailboxUpn ?? string.Empty, value)) return;
            _settings.ApprovalMailboxUpn = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            Raise(nameof(MailboxUpn));
        }
    }

    public string LinkBaseUrl
    {
        get => _settings.ApprovalLinkBaseUrl;
        set
        {
            if (string.Equals(_settings.ApprovalLinkBaseUrl, value, StringComparison.Ordinal)) return;
            _settings.ApprovalLinkBaseUrl = value;
            Raise();
            Raise(nameof(ListenerReady));
        }
    }

    public string TenantLabel => _workspace.Tenant is null ? "No tenant connected" : _workspace.Tenant.TenantName;

    public string PlanSummary => _plan is null
        ? "Build a change plan in Deployment first: the approval request carries its summary and detail."
        : $"{_plan.Title} · {_plan.Operations.Count} operation(s) · created {_plan.CreatedUtc:u} · plan {_plan.Id}";

    public IReadOnlyList<ApproverInvitation> VerifiedApprovers() =>
        Invitations.Where(i => i.Status is ApproverStatus.Verified or ApproverStatus.Accepted).ToArray();

    /// <summary>
    /// Which stages the accepted approvers cover. A stage with no accepted approver stalls the plan
    /// there, so the page shows the gap instead of letting it surface at the approval slide.
    /// </summary>
    public StageCoverage Coverage => StageCoverage.Of(VerifiedApprovers().Select(a => a.Role));

    /// <summary>
    /// The plan's approval request. A decision can only be recorded while it is submitted and on the
    /// approver's stage, so the page says where the plan stands before it mails anyone.
    /// </summary>
    public string PlanApprovalSummary
    {
        get
        {
            if (_plan is null) return "No plan loaded.";
            if (_planApproval is null) return "Approval request: none. Submit the plan on the Deployment page.";
            if (_planApproval.State == ApprovalState.Draft) return "Approval request: not submitted.";

            if (_planApproval.State is ApprovalState.PendingSecurity
                or ApprovalState.PendingCompliance
                or ApprovalState.PendingCab)
            {
                var stage = ApprovalRoleStage.Label(ApprovalWorkflow.CurrentStage(_planApproval));
                return $"Approval request: submitted, at the {stage} stage.";
            }

            return $"Approval request: {_planApproval.State}.";
        }
    }

    public bool HasUnsubmittedApproval =>
        _plan is not null && (_planApproval is null || _planApproval.State == ApprovalState.Draft);

    public string PlanApprovalWarning => HasUnsubmittedApproval
        ? "This plan's approval request is not submitted, so every Approve or Deny click is refused. " +
          "Submit the plan for approval on the Deployment page first; the same links work after that."
        : string.Empty;

    public string StageCoverageSummary => Coverage.Summary;

    public string StageCoverageWarning => Coverage.Warning;

    public bool HasStageGap => !Coverage.IsComplete;

    public string RecipientSummary
    {
        get
        {
            var recipients = VerifiedApprovers();
            return recipients.Count == 0
                ? "No accepted approver yet: invite a user, then have them accept and verify the invitation."
                : $"{recipients.Count} recipient(s): {string.Join(", ", recipients.Select(a => a.Upn))}";
        }
    }

    public string DecisionSummary
    {
        get
        {
            if (_plan is null) return "No plan selected.";
            var forPlan = Decisions.Where(d => d.PlanId == _plan.Id).ToArray();
            if (forPlan.Length == 0) return "No decision recorded for this plan yet.";

            var approved = forPlan.Count(d => d.Decision == ApprovalDecision.Approve);
            var denied = forPlan.Count(d => d.Decision == ApprovalDecision.Reject);
            var changes = forPlan.Count(d => d.Decision == ApprovalDecision.RequestChanges);
            return $"{approved} approved · {denied} denied · {changes} requested changes (of {VerifiedApprovers().Count} invited)";
        }
    }

    public string StatusMessage
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public string ListenerStatus
    {
        get => _listenerStatus;
        private set => SetProperty(ref _listenerStatus, value);
    }

    public bool ListenerReady => Uri.TryCreate(LinkBaseUrl, UriKind.Absolute, out var uri) &&
                                 (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    public ICommand LoadUsersCommand { get; }
    public ICommand InviteCommand { get; }
    public ICommand AcceptInvitationCommand { get; }
    public ICommand VerifyCommand { get; }
    public ICommand SendRequestCommand { get; }
    public ICommand CheckRepliesCommand { get; }
    public ICommand StartListenerCommand { get; }
    public ICommand StopListenerCommand { get; }
    public ICommand RefreshSettingsCommand { get; }

    public override async Task RefreshAsync()
    {
        await LoadSettingsAsync().ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);
    }

    private async Task LoadSettingsAsync()
    {
        _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
        _workflow.Policy = _settings.ApprovalPolicy;
        Raise(nameof(MailboxUpn));
        Raise(nameof(LinkBaseUrl));
        Raise(nameof(ListenerReady));
    }

    private async Task ReloadAsync()
    {
        var tenantId = _workspace.Tenant?.TenantId ?? _settings.Auth.TenantId;
        Invitations.Clear();
        Decisions.Clear();
        Candidates.Clear();
        _planApproval = null;

        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            foreach (var invitation in await _workflow.ListAsync(tenantId).ConfigureAwait(true))
            {
                Invitations.Add(invitation);
            }

            foreach (var decision in await _workflow.DecisionsAsync(tenantId).ConfigureAwait(true))
            {
                Decisions.Add(decision);
            }

            var plans = await _plans.ListAsync(tenantId, 1).ConfigureAwait(true);
            _plan = plans.Count > 0 ? plans[0] : null;

            if (_plan is not null && _approvals is not null)
            {
                _planApproval = await _approvals.GetByPlanAsync(_plan.Id).ConfigureAwait(true);
            }
        }
        else
        {
            _plan = null;
        }

        Raise(nameof(TenantLabel));
        Raise(nameof(PlanSummary));
        Raise(nameof(RecipientSummary));
        Raise(nameof(PlanApprovalSummary));
        Raise(nameof(HasUnsubmittedApproval));
        Raise(nameof(PlanApprovalWarning));
        Raise(nameof(StageCoverageSummary));
        Raise(nameof(StageCoverageWarning));
        Raise(nameof(HasStageGap));
        Raise(nameof(DecisionSummary));
        RaiseCommandStates();
    }

    private async Task LoadUsersAsync()
    {
        if (_settings.Auth.TenantId.Length == 0)
        {
            StatusMessage = "Connect a tenant in Settings first; the approver list is read from it.";
            return;
        }

        Busy = true;
        try
        {
            var users = await _directory.ListUsersAsync(_settings.Auth).ConfigureAwait(true);
            Candidates.Clear();
            foreach (var user in users) Candidates.Add(user);

            StatusMessage = users.Count == 0
                ? "The tenant returned no users with a user principal name."
                : $"{users.Count} tenant user(s) loaded. Select one, choose the approver role and invite.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Tenant users could not be read: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task InviteAsync()
    {
        if (SelectedUser is null) return;

        var tenantId = _settings.Auth.TenantId;
        Busy = true;
        try
        {
            var result = await _workflow.InviteAsync(tenantId, SelectedUser, SelectedRole, Environment.UserName)
                .ConfigureAwait(true);

            StatusMessage = result.Message;
            if (!result.Succeeded || result.Invitation is null || result.Token is null) return;

            if (!Uri.TryCreate(LinkBaseUrl, UriKind.Absolute, out var baseUri))
            {
                StatusMessage = $"{result.Message} Set the approval link base URL before the invitation mail can be sent.";
                return;
            }

            var mailbox = _settings.ApprovalMailboxUpn;
            if (string.IsNullOrWhiteSpace(mailbox))
            {
                StatusMessage = $"{result.Message} Set the sending mailbox before the invitation mail can be sent.";
                return;
            }

            var mail = ApprovalMailBuilder.BuildInvitation(
                result.Invitation, result.Token, baseUri,
                _workspace.Tenant?.TenantName ?? "the tenant");

            await _mailer.SendAsync(_settings.Auth, mailbox, mail).ConfigureAwait(true);
            StatusMessage = $"{result.Message} Invitation mailed to {result.Invitation.Upn}.";
            await ReloadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Invitation failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task AcceptInvitationAsync()
    {
        Busy = true;
        try
        {
            var result = await _workflow.AcceptAsync(
                _settings.Auth.TenantId, InvitationToken, Environment.UserName).ConfigureAwait(true);

            StatusMessage = result.Message;
            await ReloadAsync().ConfigureAwait(true);
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task VerifyAsync(object? parameter)
    {
        if (parameter is not ApproverInvitation invitation) return;

        Busy = true;
        try
        {
            var users = await _directory.ListUsersAsync(_settings.Auth).ConfigureAwait(true);
            var match = users.FirstOrDefault(u =>
                string.Equals(u.UserPrincipalName, invitation.Upn, StringComparison.OrdinalIgnoreCase));

            var result = await _workflow.VerifyAsync(invitation, match, Environment.UserName).ConfigureAwait(true);
            StatusMessage = result.Message;
            await ReloadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Verification failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task SendRequestAsync()
    {
        if (_plan is null) return;

        var mailbox = _settings.ApprovalMailboxUpn;
        if (string.IsNullOrWhiteSpace(mailbox))
        {
            StatusMessage = "Set the mailbox the registered application sends approval mail from.";
            return;
        }

        if (!Uri.TryCreate(LinkBaseUrl, UriKind.Absolute, out var decisionBase))
        {
            StatusMessage = "Set the approval link base URL the Approve and Deny buttons point at.";
            return;
        }

        Busy = true;
        try
        {
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);

            var planHash = ChangePlanHasher.Compute(_plan);
            var recipients = VerifiedApprovers();
            var messages = ApprovalMailBuilder.BuildRequest(
                _plan, planHash, recipients, decisionBase,
                _workspace.Tenant?.TenantName ?? "the tenant", AttachPlan, _planApproval);

            foreach (var message in messages)
            {
                await _mailer.SendAsync(_settings.Auth, mailbox, message).ConfigureAwait(true);
            }

            await _workflow.RecordRequestSentAsync(_plan, planHash, recipients, Environment.UserName).ConfigureAwait(true);
            var gap = Coverage.Warning;
            var notSubmitted = PlanApprovalWarning;
            StatusMessage = $"Approval request mailed to {messages.Count} approver(s). Plan {_plan.Id}, hash {planHash[..12]}." +
                            (notSubmitted.Length == 0 ? string.Empty : $" {notSubmitted}") +
                            (gap.Length == 0 ? string.Empty : $" {gap}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"The approval request could not be sent: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task CheckRepliesAsync()
    {
        var mailbox = _settings.ApprovalMailboxUpn;
        if (string.IsNullOrWhiteSpace(mailbox))
        {
            StatusMessage = "Set the mailbox the application reads approval replies from.";
            return;
        }

        Busy = true;
        try
        {
            var since = _clock.UtcNow.AddDays(-7);
            var messages = await _inbox.ListAsync(_settings.Auth, mailbox, since).ConfigureAwait(true);
            var recorded = 0;
            var ignored = 0;

            foreach (var message in messages)
            {
                var reply = ApprovalReplyParser.Parse(message.Subject, message.Body);
                if (!reply.HasDecision || reply.PlanId is null) { ignored++; continue; }

                var plan = await _plans.GetAsync(reply.PlanId.Value).ConfigureAwait(true);
                if (plan is null) { ignored++; continue; }

                var result = await _workflow.DecideFromLinkAsync(
                    plan, ChangePlanHasher.Compute(plan), reply.Token, reply.Decision,
                    new DecisionNote("reply", reply.Comment), message.FromAddress).ConfigureAwait(true);

                if (result.Succeeded) recorded++;
                else ignored++;
            }

            StatusMessage = $"{messages.Count} mailbox message(s): {recorded} decision(s) recorded, {ignored} ignored.";
            await ReloadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Replies could not be read: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private void StartListener()
    {
        if (!Uri.TryCreate(LinkBaseUrl, UriKind.Absolute, out var baseUri))
        {
            ListenerStatus = "Set an absolute approval link base URL first.";
            return;
        }

        _listener?.Dispose();
        _listener = new ApprovalLinkListener(baseUri, HandleLinkAsync);
        _listener.Start();

        ListenerStatus = _listener.IsRunning
            ? $"Listening on {_listener.BaseUrl} — mail buttons land here while the app is open."
            : _listener.LastError ?? "The listener could not start.";
        RaiseCommandStates();
    }

    private void StopListener()
    {
        _listener?.Stop();
        ListenerStatus = "Local approval listener stopped.";
        RaiseCommandStates();
    }

    /// <summary>What a mail button does: accept an invitation or record one decision.</summary>
    private async Task<string> HandleLinkAsync(ApprovalLinkRequest request)
    {
        var tenantId = await TenantIdAsync().ConfigureAwait(false);

        if (request.InvitationToken is { Length: > 0 } invitationToken)
        {
            var accepted = await _workflow.AcceptAsync(tenantId, invitationToken, "approval link")
                .ConfigureAwait(false);
            await ReloadAsync().ConfigureAwait(false);
            return accepted.Message;
        }

        if (request.PlanId is not { } planId || string.IsNullOrWhiteSpace(request.DecisionToken))
        {
            return "This approval link is not complete.";
        }

        var plan = await _plans.GetAsync(planId).ConfigureAwait(false);
        if (plan is null)
        {
            return $"Plan {planId} is not in this workstation's store.";
        }

        var result = await _workflow.DecideFromLinkAsync(
            plan, ChangePlanHasher.Compute(plan), request.DecisionToken, request.Decision,
            new DecisionNote("link", string.Empty), "approval link").ConfigureAwait(false);

        await ReloadAsync().ConfigureAwait(false);
        return result.Message;
    }

    private async Task<string> TenantIdAsync() =>
        _workspace.Tenant?.TenantId ?? (await _settingsStore.LoadAsync().ConfigureAwait(false)).Auth.TenantId;

    private void RaiseCommandStates()
    {
        (LoadUsersCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (InviteCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (AcceptInvitationCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (VerifyCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (SendRequestCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (CheckRepliesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (StartListenerCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (StopListenerCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }

    /// <summary>Stops the local approval listener and frees its socket when the shell closes.</summary>
    public void Dispose()
    {
        _listener?.Stop();
        _listener?.Dispose();
        _listener = null;
    }
}
