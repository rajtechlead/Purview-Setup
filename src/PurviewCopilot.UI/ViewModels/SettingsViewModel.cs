using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Ai;
using PurviewCopilot.Application.Approvals;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Safety;
using PurviewCopilot.Application.Settings;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Auth;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

public sealed class AiProviderRow : ObservableObject
{
    private bool _enabled;
    private string _status = string.Empty;

    public AiProviderRow(AiProviderDescriptor descriptor)
    {
        Descriptor = descriptor;
        _enabled = descriptor.Enabled;
    }

    public AiProviderDescriptor Descriptor { get; private set; }
    public string DisplayName => Descriptor.DisplayName;
    public string Kind => Descriptor.Kind.ToString();
    public bool IsLocal => Descriptor.IsLocal;
    public string Endpoint => Descriptor.Endpoint;
    public string Model => Descriptor.Model;
    public string PriorityText => $"#{Descriptor.Priority}";

    public void UpdatePriority(int priority)
    {
        Descriptor = Descriptor with { Priority = priority };
        Raise(nameof(PriorityText));
    }

    public bool Enabled
    {
        get => _enabled;
        set => SetProperty(ref _enabled, value);
    }

    /// <summary>Result of the last Connect action for this row; transient and never persisted.</summary>
    public string Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }
}

public sealed class SettingsViewModel : PageViewModel
{
    private readonly GovernanceWorkspace _workspace;
    private readonly ISettingsStore _settingsStore;
    private readonly ICertificateService _certificates;
    private readonly ConnectionVerifier _verifier;
    private readonly IAuditLog _auditLog;
    private readonly Func<string, AuthConfiguration, IKeyVaultCertificateStore> _keyVaultFactory;
    private readonly AuthenticationProvisioningService _authProvisioning;
    private string _provisionRollback = string.Empty;
    private AppSettings _settings = AppSettings.CreateDefault();
    private readonly CertificateExpiryWarningWindow _certificateWarningWindow = new();
    private readonly ApprovalQuorumEditor _quorumEditor = new();
    private readonly AiProviderListEditor _providerEditor = new();
    private readonly AiProviderConnectionTester _providerTester;
    private readonly IAdministratorSignIn _administratorSignIn;
    private readonly IThemeController _themeController;

    private string _tenantId = string.Empty;
    private string _clientId = string.Empty;
    private string _thumbprint = string.Empty;
    private string _clientSecret = string.Empty;
    private AuthMode _authMode = AuthMode.Certificate;
    private CloudEnvironment _cloud = CloudEnvironment.Commercial;
    private AiRedactionMode _redactionMode = AiRedactionMode.Tokenize;
    private bool _cloudAiEnabled = true;
    private bool _offlineMode;
    private bool _requirePromptReview = true;
    private int _securityApprovals = 1;
    private int _complianceApprovals = 1;
    private int _cabApprovals = 1;
    private string _certSubject = WindowsCertificateService.DefaultSubject;
    private int _certMonths = 12;
    private int _certificateExpiryWarningDays = 30;
    private string _pfxPassword = string.Empty;
    private string _status = "Settings loaded.";
    private string _auditStatus = "Audit chain not verified in this session.";
    private string _tenantDisplayName = string.Empty;
    private string _tenantAccessText = $"{Environment.UserName}=ApplicationAdministrator";
    private string _licensePricesText = string.Empty;
    private string _keyVaultUri = string.Empty;
    private string _keyVaultSecretName = "purview-copilot-cert";
    private string _keyVaultStatus = "Key Vault is optional; the Windows store remains the default.";
    private TenantProfile? _selectedTenant;
    private bool _busy;
    private string _provisionDisplayName = "Purview Deployment & Governance Assistant";
    private string _provisionOwners = string.Empty;
    private CertificateAlgorithm _provisionAlgorithm = CertificateAlgorithm.Rsa4096;
    private int _provisionMonths = 12;
    private int _provisionSecretMonths = 12;
    private ProvisioningEnvironment _provisionEnvironment = ProvisioningEnvironment.Production;
    private bool _provisionDryRun = true;
    private bool _provisionAcknowledge;
    private string _provisionStatus = "No provisioning run in this session.";
    private string _provisionSteps = string.Empty;
    private TenantEnvironment _environment = TenantEnvironment.Unknown;
    private bool _sandboxValidated;
    private bool _exceptionDocumented;
    private readonly ProductionConfirmation _productionConfirmation = new();
    private bool _disclaimerChecked;
    private string _disclaimerStatus = "The disclaimer has not been acknowledged.";
    private AppTheme _theme = AppTheme.System;
    private string _themeProblem = string.Empty;
    private string _themeDetail = string.Empty;
    private readonly ProvisioningWizard _wizard = new();
    private AuthMode _wizardAuthMode = AuthMode.Certificate;
    private string _wizardAdministratorStatus = "No administrator sign-in in this session.";
    private string _wizardStatus = "Choose a method, then sign in as a tenant administrator.";
    private AiProviderDescriptor? _selectedBuiltInProvider;
    private string _providerStatus = "Connect a built-in provider or add a custom provider. The auto-switch order is unchanged.";
    private string _newProviderName = string.Empty;
    private AiProviderKind _newProviderKind = AiProviderKind.Custom;
    private string _newProviderEndpoint = string.Empty;
    private string _newProviderModel = string.Empty;
    private string _newProviderApiKeyRef = string.Empty;
    private string _newBuiltInEndpoint = string.Empty;
    private string _newBuiltInModel = string.Empty;
    private string _newBuiltInKeyRef = string.Empty;
    private bool _newProviderIsLocal;

    public SettingsViewModel(
        GovernanceWorkspace workspace,
        ISettingsStore settingsStore,
        ICertificateService certificates,
        ConnectionVerifier verifier,
        IAuditLog auditLog,
        Func<string, AuthConfiguration, IKeyVaultCertificateStore> keyVaultFactory,
        AuthenticationProvisioningService authProvisioning,
        AiProviderConnectionTester providerTester,
        IAdministratorSignIn administratorSignIn,
        IThemeController themeController)
    {
        _workspace = workspace;
        _settingsStore = settingsStore;
        _certificates = certificates;
        _verifier = verifier;
        _auditLog = auditLog;
        _keyVaultFactory = keyVaultFactory;
        _authProvisioning = authProvisioning;
        _providerTester = providerTester;
        _administratorSignIn = administratorSignIn;
        _themeController = themeController;

        ProvisionCommand = new AsyncRelayCommand(ProvisionAsync, () => !Busy);
        SaveProvisionRollbackCommand = new RelayCommand(SaveProvisionRollback);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !Busy);
        CreateCertificateCommand = new RelayCommand(CreateCertificate);
        ImportCertificateCommand = new RelayCommand(ImportCertificate);
        ExportCertificateCommand = new RelayCommand(ExportCertificate);
        RemoveCertificateCommand = new RelayCommand(RemoveCertificate);
        RotateCertificateCommand = new RelayCommand(RotateCertificate);
        TestConnectionCommand = new AsyncRelayCommand(TestConnectionAsync, () => !Busy);
        RefreshCertificatesCommand = new RelayCommand(LoadCertificates);
        VerifyAuditCommand = new AsyncRelayCommand(VerifyAuditAsync, () => !Busy);
        SaveTenantCommand = new AsyncRelayCommand(SaveTenantAsync, () => !Busy);
        ActivateTenantCommand = new AsyncRelayCommand(ActivateTenantAsync, () => !Busy && SelectedTenant is not null);
        MoveProviderUpCommand = new RelayCommand(p => MoveProvider(p as AiProviderRow, -1));
        MoveProviderDownCommand = new RelayCommand(p => MoveProvider(p as AiProviderRow, 1));
        UploadKeyVaultCommand = new AsyncRelayCommand(UploadKeyVaultAsync, () => !Busy);
        DownloadKeyVaultCommand = new AsyncRelayCommand(DownloadKeyVaultAsync, () => !Busy);
        AcknowledgeDisclaimerCommand = new AsyncRelayCommand(AcknowledgeDisclaimerAsync, () => !Busy && DisclaimerChecked);
        WizardSignInCommand = new AsyncRelayCommand(WizardSignInAsync, () => !Busy);
        WizardProvisionCommand = new AsyncRelayCommand(WizardProvisionAsync, () => !Busy && WizardCanProvision);
        ConnectProviderCommand = new AsyncRelayCommand(p => ConnectProviderAsync(p as AiProviderRow));
        AddBuiltInProviderCommand = new RelayCommand(AddBuiltInProvider, () => SelectedBuiltInProvider is not null);
        AddCustomProviderCommand = new RelayCommand(AddCustomProvider);
        RemoveProviderCommand = new RelayCommand(p => RemoveProvider(p as AiProviderRow));
    }

    public override string Title => "Settings";
    public override string Subtitle => "Connection, certificate lifecycle, AI providers and privacy guardrails.";

    public IReadOnlyList<AuthMode> AuthModes { get; } = Enum.GetValues<AuthMode>();
    public IReadOnlyList<CloudEnvironment> CloudEnvironments { get; } = Enum.GetValues<CloudEnvironment>();
    public IReadOnlyList<CertificateAlgorithm> CertificateAlgorithms { get; } = Enum.GetValues<CertificateAlgorithm>();
    public IReadOnlyList<int> CertificateValidityMonths { get; } = AuthenticationProvisioningService.SupportedValidityMonths;
    public IReadOnlyList<int> SecretValidityMonths { get; } = AuthenticationProvisioningService.SupportedSecretMonths;
    public IReadOnlyList<ProvisioningEnvironment> ProvisioningEnvironments { get; } = Enum.GetValues<ProvisioningEnvironment>();
    public IReadOnlyList<TenantEnvironment> Environments { get; } = Enum.GetValues<TenantEnvironment>();
    public IReadOnlyList<AiRedactionMode> RedactionModes { get; } = Enum.GetValues<AiRedactionMode>();

    public ObservableCollection<CertificateInfo> Certificates { get; } = new();
    public ObservableCollection<AiProviderRow> Providers { get; } = new();
    public ObservableCollection<TenantProfile> TenantProfiles { get; } = new();

    public string TenantId { get => _tenantId; set => SetProperty(ref _tenantId, value); }
    public string ClientId { get => _clientId; set => SetProperty(ref _clientId, value); }
    public string Thumbprint { get => _thumbprint; set => SetProperty(ref _thumbprint, value); }
    public string ClientSecret { get => _clientSecret; set => SetProperty(ref _clientSecret, value); }
    public AuthMode AuthMode { get => _authMode; set => SetProperty(ref _authMode, value); }
    public CloudEnvironment Cloud { get => _cloud; set => SetProperty(ref _cloud, value); }
    public AiRedactionMode RedactionMode { get => _redactionMode; set => SetProperty(ref _redactionMode, value); }
    public bool CloudAiEnabled { get => _cloudAiEnabled; set => SetProperty(ref _cloudAiEnabled, value); }
    public bool OfflineMode { get => _offlineMode; set => SetProperty(ref _offlineMode, value); }
    public bool RequirePromptReview { get => _requirePromptReview; set => SetProperty(ref _requirePromptReview, value); }

    public int SecurityApprovals { get => _securityApprovals; set => SetProperty(ref _securityApprovals, value); }
    public int ComplianceApprovals { get => _complianceApprovals; set => SetProperty(ref _complianceApprovals, value); }
    public int CabApprovals { get => _cabApprovals; set => SetProperty(ref _cabApprovals, value); }
    public string CertificateSubject { get => _certSubject; set => SetProperty(ref _certSubject, value); }
    public int CertificateMonths { get => _certMonths; set => SetProperty(ref _certMonths, value); }
    public int CertificateExpiryWarningDays
    {
        get => _certificateExpiryWarningDays;
        set
        {
            if (SetProperty(ref _certificateExpiryWarningDays, Math.Max(0, value)))
                Raise(nameof(CertificateWarning));
        }
    }
    public string PfxPassword { get => _pfxPassword; set => SetProperty(ref _pfxPassword, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string AuditStatus { get => _auditStatus; private set => SetProperty(ref _auditStatus, value); }
    public string TenantDisplayName { get => _tenantDisplayName; set => SetProperty(ref _tenantDisplayName, value); }
    public string TenantAccessText { get => _tenantAccessText; set => SetProperty(ref _tenantAccessText, value); }
    public string LicensePricesText { get => _licensePricesText; set => SetProperty(ref _licensePricesText, value); }
    public string KeyVaultUri { get => _keyVaultUri; set => SetProperty(ref _keyVaultUri, value); }
    public string KeyVaultSecretName { get => _keyVaultSecretName; set => SetProperty(ref _keyVaultSecretName, value); }
    public string KeyVaultStatus { get => _keyVaultStatus; private set => SetProperty(ref _keyVaultStatus, value); }
    public bool Busy { get => _busy; private set => SetProperty(ref _busy, value); }

    public string ProvisionDisplayName { get => _provisionDisplayName; set => SetProperty(ref _provisionDisplayName, value); }
    public string ProvisionOwners { get => _provisionOwners; set => SetProperty(ref _provisionOwners, value); }
    public CertificateAlgorithm ProvisionAlgorithm { get => _provisionAlgorithm; set => SetProperty(ref _provisionAlgorithm, value); }
    public int ProvisionMonths { get => _provisionMonths; set => SetProperty(ref _provisionMonths, value); }
    public int ProvisionSecretMonths { get => _provisionSecretMonths; set => SetProperty(ref _provisionSecretMonths, value); }
    public ProvisioningEnvironment ProvisionEnvironment { get => _provisionEnvironment; set => SetProperty(ref _provisionEnvironment, value); }
    public bool ProvisionDryRun { get => _provisionDryRun; set => SetProperty(ref _provisionDryRun, value); }
    public bool ProvisionAcknowledge { get => _provisionAcknowledge; set => SetProperty(ref _provisionAcknowledge, value); }
    public string ProvisionStatus { get => _provisionStatus; private set => SetProperty(ref _provisionStatus, value); }
    public string ProvisionSteps { get => _provisionSteps; private set => SetProperty(ref _provisionSteps, value); }

    public TenantEnvironment SelectedEnvironment { get => _environment; set => SetProperty(ref _environment, value); }
    public bool SandboxValidated { get => _sandboxValidated; set => SetProperty(ref _sandboxValidated, value); }
    public bool ExceptionDocumented { get => _exceptionDocumented; set => SetProperty(ref _exceptionDocumented, value); }
    public bool ProductionConfirmed
    {
        get => _productionConfirmation.IsConfirmed;
        set
        {
            if (value) _productionConfirmation.Confirm();
            else _productionConfirmation.Reset();
            Raise();
        }
    }
    public bool DisclaimerChecked
    {
        get => _disclaimerChecked;
        set
        {
            if (SetProperty(ref _disclaimerChecked, value))
                (AcknowledgeDisclaimerCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }
    public string DisclaimerStatus { get => _disclaimerStatus; private set => SetProperty(ref _disclaimerStatus, value); }
    public string DisclaimerText => DisclaimerPolicy.Text;
    public string DisclaimerVersion => $"Disclaimer {DisclaimerPolicy.Version} · {DisclaimerPolicy.LegalStatus}";
    public ICommand AcknowledgeDisclaimerCommand { get; }
    public ICommand WizardSignInCommand { get; }
    public ICommand WizardProvisionCommand { get; }
    public ICommand ConnectProviderCommand { get; }
    public ICommand AddBuiltInProviderCommand { get; }
    public ICommand AddCustomProviderCommand { get; }
    public ICommand RemoveProviderCommand { get; }

    public IReadOnlyList<AiProviderDescriptor> BuiltInProviders { get; } = AiProviderPresets.All;
    public IReadOnlyList<AiProviderKind> ProviderKinds { get; } = Enum.GetValues<AiProviderKind>();

    public AiProviderDescriptor? SelectedBuiltInProvider
    {
        get => _selectedBuiltInProvider;
        set
        {
            if (!SetProperty(ref _selectedBuiltInProvider, value)) return;

            // Prefill the editable fields from the preset so the owner can change the endpoint,
            // model or key variable before adding it.
            NewBuiltInEndpoint = value?.Endpoint ?? string.Empty;
            NewBuiltInModel = value?.Model ?? string.Empty;
            NewBuiltInKeyRef = value?.ApiKeyRef ?? string.Empty;
            (AddBuiltInProviderCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    public string ProviderStatus
    {
        get => _providerStatus;
        private set => SetProperty(ref _providerStatus, value);
    }

    public string NewProviderName { get => _newProviderName; set => SetProperty(ref _newProviderName, value); }
    public AiProviderKind NewProviderKind { get => _newProviderKind; set => SetProperty(ref _newProviderKind, value); }
    public string NewProviderEndpoint { get => _newProviderEndpoint; set => SetProperty(ref _newProviderEndpoint, value); }
    public string NewProviderModel { get => _newProviderModel; set => SetProperty(ref _newProviderModel, value); }
    public string NewProviderApiKeyRef { get => _newProviderApiKeyRef; set => SetProperty(ref _newProviderApiKeyRef, value); }
    public bool NewProviderIsLocal { get => _newProviderIsLocal; set => SetProperty(ref _newProviderIsLocal, value); }
    public string NewBuiltInEndpoint { get => _newBuiltInEndpoint; set => SetProperty(ref _newBuiltInEndpoint, value); }
    public string NewBuiltInModel { get => _newBuiltInModel; set => SetProperty(ref _newBuiltInModel, value); }
    public string NewBuiltInKeyRef { get => _newBuiltInKeyRef; set => SetProperty(ref _newBuiltInKeyRef, value); }

    public IReadOnlyList<AppTheme> Themes { get; } = Enum.GetValues<AppTheme>();
    public IReadOnlyList<AuthMode> WizardAuthModes { get; } = new[] { AuthMode.Certificate, AuthMode.ClientSecret };
    public IReadOnlyList<GraphPermission> WizardPermissions { get; } = GraphPermissionManifest.Provisioned;
    public IReadOnlyList<int> WizardDurations => _wizard.Durations;
    public bool WizardCanProvision => _wizard.CanProvision;

    public AppTheme Theme
    {
        get => _theme;
        set
        {
            if (!SetProperty(ref _theme, value)) return;

            var applied = _themeController.Apply(value);
            _themeProblem = applied.Problem ?? string.Empty;
            _themeDetail = applied.Detail ?? string.Empty;
            if (!applied.Applied)
            {
                Status = $"The theme was not applied: {_themeProblem}";
            }

            Raise(nameof(ThemeStatus));
        }
    }

    public string ThemeStatus => _themeProblem.Length > 0
        ? $"The palette did not switch: {_themeProblem}"
        : Theme == AppTheme.System
            ? "Follows the Windows app theme. Applied immediately; save settings to keep it."
            : $"{Theme} theme applied immediately{(_themeDetail.Length > 0 ? $" ({_themeDetail})" : string.Empty)}. Save settings to keep it.";

    public AuthMode WizardAuthMode
    {
        get => _wizardAuthMode;
        set
        {
            if (_wizardAuthMode == value) return;
            _wizardAuthMode = value;

            // A client secret is lab-only by policy, so the environment follows the method.
            if (value == AuthMode.ClientSecret) ProvisionEnvironment = ProvisioningEnvironment.Lab;

            _wizard.SelectMode(value);
            Raise(nameof(WizardUsesCertificate));
            Raise(nameof(WizardDurations));
            Raise(nameof(WizardMonths));
            Raise(nameof(WizardSummary));
            Raise(nameof(WizardCanProvision));
            Raise(nameof(WizardAdministratorVerified));
            RaiseWizardCommands();
        }
    }

    public bool WizardUsesCertificate => _wizard.UsesCertificate;

    public int WizardMonths
    {
        get => _wizard.Months;
        set
        {
            if (!_wizard.SelectMonths(value)) return;
            Raise(nameof(WizardMonths));
            Raise(nameof(WizardSummary));
        }
    }

    public bool WizardAdministratorVerified
    {
        get => _wizard.AdministratorSignedIn;
        private set
        {
            if (!_wizard.MarkAdministratorSignedIn(value)) return;
            Raise(nameof(WizardAdministratorVerified));
            Raise(nameof(WizardCanProvision));
            RaiseWizardCommands();
        }
    }

    public string WizardAdministratorStatus
    {
        get => _wizardAdministratorStatus;
        private set => SetProperty(ref _wizardAdministratorStatus, value);
    }

    public bool WizardPermissionsReviewed
    {
        get => _wizard.PermissionsReviewed;
        set
        {
            if (!_wizard.ReviewPermissions(value)) return;
            Raise(nameof(WizardPermissionsReviewed));
            Raise(nameof(WizardCanProvision));
            RaiseWizardCommands();
        }
    }

    public string WizardStatus
    {
        get => _wizardStatus;
        private set => SetProperty(ref _wizardStatus, value);
    }

    public string WizardSummary => _wizard.Summary;

    public TenantProfile? SelectedTenant
    {
        get => _selectedTenant;
        set
        {
            if (SetProperty(ref _selectedTenant, value))
            {
                if (value is not null)
                {
                    TenantAccessText = TenantAccessPolicy.Format(value.Access);
                }

                (ActivateTenantCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public string CertificateWarning
    {
        get
        {
            return CertificateLifecyclePolicy.BuildExpiryWarning(
                Certificates, CertificateExpiryWarningDays, DateTimeOffset.UtcNow);
        }
    }

    public ICommand ProvisionCommand { get; }
    public ICommand SaveProvisionRollbackCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand CreateCertificateCommand { get; }
    public ICommand ImportCertificateCommand { get; }
    public ICommand ExportCertificateCommand { get; }
    public ICommand RemoveCertificateCommand { get; }
    public ICommand RotateCertificateCommand { get; }
    public ICommand TestConnectionCommand { get; }
    public ICommand RefreshCertificatesCommand { get; }
    public ICommand VerifyAuditCommand { get; }
    public ICommand SaveTenantCommand { get; }
    public ICommand ActivateTenantCommand { get; }
    public ICommand MoveProviderUpCommand { get; }
    public ICommand MoveProviderDownCommand { get; }
    public ICommand UploadKeyVaultCommand { get; }
    public ICommand DownloadKeyVaultCommand { get; }

    public override async Task RefreshAsync()
    {
        _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
        Theme = _settings.Theme;
        CertificateExpiryWarningDays = _certificateWarningWindow.Load(_settings);

        TenantId = _settings.Auth.TenantId;
        ClientId = _settings.Auth.ClientId;
        Thumbprint = _settings.Auth.CertificateThumbprint ?? string.Empty;
        AuthMode = _settings.Auth.Mode;
        Cloud = _settings.Auth.Cloud;
        RedactionMode = _settings.RedactionMode;
        CloudAiEnabled = _settings.CloudAiEnabled;
        OfflineMode = _settings.OfflineMode;
        RequirePromptReview = _settings.RequirePromptReview;
        _quorumEditor.Load(_settings);
        SecurityApprovals = _quorumEditor.SecurityApprovals;
        ComplianceApprovals = _quorumEditor.ComplianceApprovals;
        CabApprovals = _quorumEditor.CabApprovals;
        SelectedEnvironment = _settings.Environment;
        SandboxValidated = _settings.SandboxValidated;
        ExceptionDocumented = _settings.ExceptionDocumented;
        DisclaimerStatus = _settings.Disclaimer is { } acknowledgement
            ? $"Accepted by {acknowledgement.AcceptedBy} at {acknowledgement.AcceptedUtc:u} for {acknowledgement.Version}."
            : "The disclaimer has not been acknowledged.";
        LicensePricesText = string.Join("; ", _settings.LicensePrices.Select(p => $"{p.Key}={p.Value.ToString(CultureInfo.InvariantCulture)}"));
        KeyVaultUri = _settings.KeyVaultUri ?? string.Empty;
        KeyVaultSecretName = string.IsNullOrWhiteSpace(_settings.KeyVaultSecretName) ? "purview-copilot-cert" : _settings.KeyVaultSecretName;

        Providers.Clear();
        foreach (var provider in _providerEditor.Load(_settings))
        {
            Providers.Add(new AiProviderRow(provider));
        }

        LoadCertificates();

        var profiles = await _workspace.LoadTenantProfilesAsync().ConfigureAwait(true);
        TenantProfiles.Clear();
        foreach (var profile in profiles)
        {
            TenantProfiles.Add(profile);
        }

        SelectedTenant ??= TenantProfiles.FirstOrDefault();
    }

    private void LoadCertificates()
    {
        Certificates.Clear();
        foreach (var certificate in _certificates.List())
        {
            Certificates.Add(certificate);
        }

        Raise(nameof(CertificateWarning));
    }

    private async Task AcknowledgeDisclaimerAsync()
    {
        if (!DisclaimerChecked)
        {
            DisclaimerStatus = "Tick the acknowledgement before continuing.";
            return;
        }

        Busy = true;
        try
        {
            var at = DateTimeOffset.UtcNow;
            var acceptance = DisclaimerPolicy.Acknowledge(
                System.Environment.UserName, at, SandboxValidated, ExceptionDocumented);
            _settings.Disclaimer = acceptance;
            _settings.Environment = SelectedEnvironment;
            _settings.SandboxValidated = SandboxValidated;
            _settings.ExceptionDocumented = ExceptionDocumented;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            await _auditLog.WriteAsync(new AuditEntry(
                Guid.NewGuid(), at, Environment.UserName, "DisclaimerAcknowledged", DisclaimerPolicy.Version,
                $"Version={acceptance.Version}; SandboxValidated={acceptance.SandboxValidated}; ExceptionDocumented={acceptance.ExceptionDocumented}; Environment={SelectedEnvironment}",
                null)).ConfigureAwait(true);
            DisclaimerStatus = $"Accepted by {acceptance.AcceptedBy} at {at:u} for {acceptance.Version}.";
        }
        catch (Exception ex)
        {
            DisclaimerStatus = $"Acknowledgement failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task SaveAsync()
    {
        Busy = true;
        try
        {
            _settings.Auth = BuildAuth();

            _certificateWarningWindow.Save(_settings, CertificateExpiryWarningDays);
            _settings.RedactionMode = RedactionMode;
            _settings.CloudAiEnabled = CloudAiEnabled;
            _settings.OfflineMode = OfflineMode;
            _settings.RequirePromptReview = RequirePromptReview;

            _quorumEditor.SecurityApprovals = SecurityApprovals;
            _quorumEditor.ComplianceApprovals = ComplianceApprovals;
            _quorumEditor.CabApprovals = CabApprovals;
            _quorumEditor.Save(_settings);

            _settings.Environment = SelectedEnvironment;
            _settings.SandboxValidated = SandboxValidated;
            _settings.ExceptionDocumented = ExceptionDocumented;
            _settings.LicensePrices = ParseLicensePrices(LicensePricesText);
            _settings.KeyVaultUri = string.IsNullOrWhiteSpace(KeyVaultUri) ? null : KeyVaultUri.Trim();
            _settings.KeyVaultSecretName = string.IsNullOrWhiteSpace(KeyVaultSecretName) ? null : KeyVaultSecretName.Trim();

            _providerEditor.Save(_settings, Providers.Select(p => p.Descriptor with { Enabled = p.Enabled }));
            _settings.Theme = Theme;

            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            Status = "Settings saved. The lab client secret is protected with Windows DPAPI; AI provider keys are read from environment variables only.";
        }
        catch (Exception ex)
        {
            Status = $"Save failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task ProvisionAsync()
    {
        if (AuthMode is not (AuthMode.Certificate or AuthMode.ClientSecret))
        {
            ProvisionStatus = "Select certificate or client-secret authentication before provisioning.";
            return;
        }

        if (ProvisionDryRun)
        {
            ProvisionStatus = "Dry run selected. Checking the request without changing the tenant...";
        }

        Busy = true;
        try
        {
            var owners = ProvisionOwners
                .Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            var result = await _authProvisioning.ProvisionAsync(
                new ProvisioningRequest(
                    TenantId.Trim(),
                    ProvisionDisplayName.Trim(),
                    AuthMode,
                    ProvisionAlgorithm,
                    ProvisionMonths,
                    ProvisionSecretMonths,
                    ProvisionEnvironment,
                    owners,
                    ProvisionDryRun,
                    ProvisionAcknowledge,
                    BuildAuth(),
                    System.Environment.UserName),
                new ProvisioningAuthorization(SelectedEnvironment, _settings.Disclaimer, _productionConfirmation))
                .ConfigureAwait(true);

            await ApplyProvisioningResultAsync(result).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            ProvisionStatus = $"Provisioning failed: {ex.Message}";
        }
        finally
        {
            ProductionConfirmed = false;
            Busy = false;
        }
    }

    private async Task ApplyProvisioningResultAsync(ProvisioningResult result)
    {
        _provisionRollback = result.RollbackScript;
        ProvisionSteps = string.Join(System.Environment.NewLine,
            result.Steps.Select(s => $"{s.Status.ToUpperInvariant(),-8} {s.Name}: {s.Detail}"));
        ProvisionStatus = result.Summary;

        if (!result.Succeeded || result.Auth is null) return;

        AuthMode = result.Auth.Mode;
        // The application and tenant the run created are the live connection; fill them in so the
        // operator never retypes ids the flow already knows.
        if (!string.IsNullOrWhiteSpace(result.Auth.TenantId)) TenantId = result.Auth.TenantId;
        ClientId = result.Auth.ClientId;
        Thumbprint = result.Auth.CertificateThumbprint ?? string.Empty;
        ClientSecret = result.Auth.ClientSecret ?? string.Empty;
        Cloud = result.Auth.Cloud;

        _settings.Auth = result.Auth;
        await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);

        try
        {
            await _workspace.SaveTenantAsync(ProvisionDisplayName, result.Auth, System.Environment.UserName).ConfigureAwait(true);
            ProvisionStatus += " Settings saved and the tenant registered.";
        }
        catch (Exception ex)
        {
            ProvisionStatus += $" Settings saved, but the tenant profile was not: {ex.Message}";
        }

        LoadCertificates();
    }

    /// <summary>
    /// Step 2 of the plug-and-play flow: prompt a tenant administrator to sign in through the
    /// supported Entra browser flow before anything is created. Re-validating the saved bootstrap
    /// connection is not a sign-in, and a build that cannot open the browser prompt fails here
    /// with a clear message instead of unlocking provisioning.
    /// </summary>
    private async Task WizardSignInAsync()
    {
        Busy = true;
        try
        {
            // No tenant id is required: the browser prompt picks the account and the tenant is read
            // from the sign-in, so the wizard can create the application without a typed id.
            var result = await _administratorSignIn.SignInAsync(TenantId.Trim()).ConfigureAwait(true);
            WizardAdministratorVerified = result.Succeeded;
            WizardAdministratorStatus = result.Message;

            if (result.Succeeded && !string.IsNullOrWhiteSpace(result.TenantId))
            {
                TenantId = result.TenantId!;
            }
            WizardStatus = result.Succeeded
                ? "Signed in interactively. Review the read-only Microsoft Graph permissions in step 3, then provision."
                : "Administrator sign-in did not complete, so provisioning stays locked.";
        }
        finally
        {
            Busy = false;
            RaiseWizardCommands();
        }
    }

    /// <summary>
    /// Step 4: one run creates the app registration, service principal, certificate or secret,
    /// uploads the credential, assigns the read-only Graph roles, grants admin consent, validates
    /// the new credential and saves it as the live tenant connection.
    /// </summary>
    private async Task WizardProvisionAsync()
    {
        if (!WizardCanProvision)
        {
            WizardStatus = "Sign in as administrator and confirm the permission review first.";
            return;
        }

        var mode = WizardAuthMode;

        Busy = true;
        try
        {
            var owners = ProvisionOwners
                .Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            var request = _wizard.CreateRequest(new ProvisioningWizardInputs(
                TenantId,
                ProvisionDisplayName,
                ProvisionAlgorithm,
                mode == AuthMode.ClientSecret ? ProvisioningEnvironment.Lab : ProvisionEnvironment,
                owners,
                false,
                ProvisionAcknowledge,
                BuildBootstrapAuth(),
                System.Environment.UserName,
                ProvisionMonths,
                ProvisionSecretMonths));

            var result = await _authProvisioning.ProvisionAsync(
                request,
                new ProvisioningAuthorization(SelectedEnvironment, _settings.Disclaimer, _productionConfirmation))
                .ConfigureAwait(true);

            await ApplyProvisioningResultAsync(result).ConfigureAwait(true);

            WizardStatus = result.Succeeded
                ? $"Connected. The {mode} credential was created, uploaded and admin-consented, and the tenant is saved as the live connection. Use Test connection above to validate it again."
                : $"Provisioning did not complete: {result.Summary}";

            if (result.Succeeded)
            {
                WizardPermissionsReviewed = false;
            }
        }
        catch (Exception ex)
        {
            WizardStatus = $"Provisioning failed: {ex.Message}";
        }
        finally
        {
            ProductionConfirmed = false;
            Busy = false;
            RaiseWizardCommands();
        }
    }

    private void RaiseWizardCommands()
    {
        (WizardProvisionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (WizardSignInCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private void SaveProvisionRollback()
    {
        if (string.IsNullOrWhiteSpace(_provisionRollback))
        {
            ProvisionStatus = "Run provisioning first to generate a rollback script.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "PowerShell script (*.ps1)|*.ps1",
            FileName = "purview-authentication-rollback.ps1"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            File.WriteAllText(dialog.FileName, _provisionRollback);
            ProvisionStatus = $"Rollback script saved to {dialog.FileName}. It is destructive; review it first.";
        }
        catch (Exception ex)
        {
            ProvisionStatus = $"Rollback script save failed: {ex.Message}";
        }
    }

    private void CreateCertificate()
    {
        try
        {
            var info = _certificates.CreateSelfSigned(CertificateSubject, CertificateMonths, installToStore: true);
            Thumbprint = info.Thumbprint;
            LoadCertificates();
            Status = $"Created certificate {info.Thumbprint} valid until {info.NotAfter:yyyy-MM-dd}. Registered to CurrentUser\\My.";
        }
        catch (Exception ex)
        {
            Status = $"Certificate creation failed: {ex.Message}";
        }
    }

    private void ImportCertificate()
    {
        var dialog = new OpenFileDialog { Filter = "PFX certificate (*.pfx)|*.pfx|All files|*.*" };
        if (dialog.ShowDialog() != true) return;

        try
        {
            var info = _certificates.ImportFromPfx(dialog.FileName, string.IsNullOrEmpty(PfxPassword) ? null : PfxPassword, true);
            Thumbprint = info.Thumbprint;
            LoadCertificates();
            Status = $"Imported {info.Thumbprint}.";
        }
        catch (Exception ex)
        {
            Status = $"Import failed: {ex.Message}";
        }
    }

    private void ExportCertificate()
    {
        if (string.IsNullOrWhiteSpace(Thumbprint))
        {
            Status = "Select or create a certificate first.";
            return;
        }

        var dialog = new SaveFileDialog { Filter = "PFX certificate (*.pfx)|*.pfx", FileName = "purview-copilot.pfx" };
        if (dialog.ShowDialog() != true) return;

        try
        {
            _certificates.ExportToPfx(Thumbprint, dialog.FileName, string.IsNullOrEmpty(PfxPassword) ? null : PfxPassword);
            Status = $"Exported to {dialog.FileName}. Protect this file — it contains a private key.";
        }
        catch (Exception ex)
        {
            Status = $"Export failed: {ex.Message}";
        }
    }

    private void RemoveCertificate()
    {
        if (string.IsNullOrWhiteSpace(Thumbprint)) return;

        try
        {
            _certificates.Remove(Thumbprint);
            Status = $"Removed {Thumbprint} from CurrentUser\\My.";
            LoadCertificates();
        }
        catch (Exception ex)
        {
            Status = $"Removal failed: {ex.Message}";
        }
    }

    private void RotateCertificate()
    {
        try
        {
            var previous = _certificates.FindByThumbprint(Thumbprint);
            var info = _certificates.Rotate(CertificateSubject, CertificateMonths, true);
            var plan = previous is null
                ? null
                : CertificateLifecyclePolicy.PlanRotation(CertificateSubject, previous, DateTimeOffset.UtcNow);

            Thumbprint = info.Thumbprint;
            LoadCertificates();
            Status = plan is null
                ? $"Rotated. New thumbprint {info.Thumbprint}. Upload it to the app registration, then remove the old certificate."
                : $"Rotated. New thumbprint {info.Thumbprint}. Keep the old key for overlap until {plan.RetireOldAfterUtc:u}: upload the new key, validate, then retire the old credential.";
        }
        catch (Exception ex)
        {
            Status = $"Rotation failed: {ex.Message}";
        }
    }

    private async Task UploadKeyVaultAsync()
    {
        if (string.IsNullOrWhiteSpace(Thumbprint))
        {
            KeyVaultStatus = "Select or create a certificate first.";
            return;
        }

        Busy = true;
        var temp = Path.Combine(Path.GetTempPath(), $"pgc-vault-{Guid.NewGuid():N}.pfx");

        try
        {
            var store = _keyVaultFactory(KeyVaultUri.Trim(), BuildAuth());
            var password = string.IsNullOrEmpty(PfxPassword) ? null : PfxPassword;

            _certificates.ExportToPfx(Thumbprint, temp, password);
            var bytes = await File.ReadAllBytesAsync(temp).ConfigureAwait(true);
            await store.UploadPfxBase64Async(KeyVaultSecretName.Trim(), Convert.ToBase64String(bytes)).ConfigureAwait(true);

            KeyVaultStatus = $"Uploaded {Thumbprint} to {KeyVaultUri.Trim()} secret '{KeyVaultSecretName.Trim()}'. The vault must grant this app secret get/set permission.";
        }
        catch (Exception ex)
        {
            KeyVaultStatus = $"Key Vault upload failed: {ex.Message}";
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
            Busy = false;
        }
    }

    private async Task DownloadKeyVaultAsync()
    {
        Busy = true;
        var temp = Path.Combine(Path.GetTempPath(), $"pgc-vault-{Guid.NewGuid():N}.pfx");

        try
        {
            var store = _keyVaultFactory(KeyVaultUri.Trim(), BuildAuth());
            var base64 = await store.DownloadPfxBase64Async(KeyVaultSecretName.Trim()).ConfigureAwait(true);

            if (string.IsNullOrWhiteSpace(base64))
            {
                KeyVaultStatus = $"Secret '{KeyVaultSecretName.Trim()}' was not found in {KeyVaultUri.Trim()}.";
                return;
            }

            await File.WriteAllBytesAsync(temp, Convert.FromBase64String(base64)).ConfigureAwait(true);
            var password = string.IsNullOrEmpty(PfxPassword) ? null : PfxPassword;
            var info = _certificates.ImportFromPfx(temp, password, installToStore: true);

            Thumbprint = info.Thumbprint;
            LoadCertificates();
            KeyVaultStatus = $"Imported {info.Thumbprint} from {KeyVaultUri.Trim()}. Register it on the app registration before testing the connection.";
        }
        catch (Exception ex)
        {
            KeyVaultStatus = $"Key Vault import failed: {ex.Message}";
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
            Busy = false;
        }
    }

    private void MoveProvider(AiProviderRow? row, int offset)
    {
        if (row is null) return;

        var current = Providers.Select(p => p.Descriptor with { Enabled = p.Enabled }).ToList();
        ApplyProviderList(AiProviderSequence.Move(current, row.Descriptor.Id, offset));

        Status = "Auto-switch order updated. Save settings to apply it; providers are tried top to bottom.";
    }

    private void ApplyProviderList(IEnumerable<AiProviderDescriptor> descriptors)
    {
        Providers.Clear();
        foreach (var descriptor in AiProviderSequence.Normalize(descriptors))
        {
            Providers.Add(new AiProviderRow(descriptor));
        }
    }

    private async Task ConnectProviderAsync(AiProviderRow? row)
    {
        if (row is null) return;

        Busy = true;
        row.Status = "Testing...";
        try
        {
            var (ok, message) = await _providerTester.TestAsync(row.Descriptor).ConfigureAwait(true);
            row.Status = (ok ? "Connected · " : "Not connected · ") + message;
            ProviderStatus = $"{row.DisplayName}: {message}";
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>Adds a preset to the auto-switch list; connect then validates its credential.</summary>
    private void AddBuiltInProvider()
    {
        var preset = SelectedBuiltInProvider;
        if (preset is null) return;

        var endpoint = NewBuiltInEndpoint.Trim();
        var model = NewBuiltInModel.Trim();

        if (endpoint.Length == 0 || model.Length == 0 || !IsUsableEndpoint(endpoint, preset.IsLocal))
        {
            ProviderStatus = "An endpoint and a model are required for a built-in provider. The endpoint must be an absolute HTTPS URL; a local provider may use HTTP on loopback only.";
            return;
        }

        var current = Providers.Select(p => p.Descriptor with { Enabled = p.Enabled }).ToList();
        if (current.Any(p => string.Equals(p.Id, preset.Id, StringComparison.OrdinalIgnoreCase)))
        {
            ProviderStatus = $"{preset.DisplayName} is already in the list. Use Connect to validate it.";
            return;
        }

        current.Add(preset with
        {
            Endpoint = endpoint,
            Model = model,
            ApiKeyRef = NewBuiltInKeyRef.Trim(),
            Enabled = true,
            Priority = current.Count + 1
        });
        ApplyProviderList(current);
        ProviderStatus = $"Added {preset.DisplayName}. Connect it to validate the configuration, then save settings.";
    }

    /// <summary>
    /// Both provider paths share one rule: absolute HTTPS, except a local provider, which may use
    /// plain HTTP on loopback only.
    /// </summary>
    private static bool IsUsableEndpoint(string endpoint, bool isLocal) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps ||
         (isLocal && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));

    private void AddCustomProvider()
    {
        var name = NewProviderName.Trim();
        var endpoint = NewProviderEndpoint.Trim();
        var model = NewProviderModel.Trim();

        if (name.Length == 0 || model.Length == 0 || !IsUsableEndpoint(endpoint, NewProviderIsLocal))
        {
            ProviderStatus = "A name, model and absolute endpoint are required. Non-local providers must use HTTPS; local providers may use HTTP on loopback only.";
            return;
        }

        var current = Providers.Select(p => p.Descriptor with { Enabled = p.Enabled }).ToList();
        var id = Slug(name);
        while (current.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            id += "-copy";
        }

        current.Add(new AiProviderDescriptor(
            id, name, NewProviderKind, endpoint, model, NewProviderApiKeyRef.Trim(),
            NewProviderIsLocal, Enabled: true, Priority: current.Count + 1,
            InputCostPer1KTokens: 0, OutputCostPer1KTokens: 0, MaxContextTokens: 8192));

        ApplyProviderList(current);
        ProviderStatus = $"Added custom provider {name}. Connect it to validate the configuration, then save settings.";

        NewProviderName = string.Empty;
        NewProviderEndpoint = string.Empty;
        NewProviderModel = string.Empty;
        NewProviderApiKeyRef = string.Empty;
    }

    private void RemoveProvider(AiProviderRow? row)
    {
        if (row is null) return;

        var current = Providers
            .Where(p => !ReferenceEquals(p, row))
            .Select(p => p.Descriptor with { Enabled = p.Enabled })
            .ToList();

        ApplyProviderList(current);
        ProviderStatus = $"Removed {row.DisplayName}. Save settings to keep the new auto-switch list.";
    }

    private static string Slug(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length);
        foreach (var character in value.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character)) builder.Append(character);
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }

        var slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "custom-provider" : slug;
    }

    private static Dictionary<string, double> ParseLicensePrices(string text)
    {
        var prices = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in text.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) ||
                !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var price) || price < 0)
            {
                throw new InvalidOperationException($"Price entry '{entry}' must be SKU=price, for example SPE_E5=57.");
            }

            prices[parts[0]] = price;
        }

        return prices;
    }

    /// <summary>
    /// The administrator sign-in is the bootstrap when no saved credential exists yet, so a first
    /// run needs no application id. A saved certificate or secret still wins, so an existing
    /// connection is never replaced mid-flow.
    /// </summary>
    private AuthConfiguration BuildBootstrapAuth()
    {
        var saved = BuildAuth();
        var hasSavedCredential =
            (saved.Mode == AuthMode.Certificate && !string.IsNullOrWhiteSpace(saved.CertificateThumbprint)) ||
            (saved.Mode == AuthMode.ClientSecret && !string.IsNullOrWhiteSpace(saved.ClientSecret));

        if (hasSavedCredential) return saved;

        return new AuthConfiguration(
            AuthMode.Interactive,
            TenantId.Trim(),
            EntraInteractiveSignIn.PublicClientId,
            null,
            null,
            null,
            saved.Cloud);
    }

    private AuthConfiguration BuildAuth() => new(
        AuthMode,
        TenantId.Trim(),
        ClientId.Trim(),
        string.IsNullOrWhiteSpace(Thumbprint) ? null : Thumbprint.Trim(),
        string.IsNullOrWhiteSpace(ClientSecret) ? null : ClientSecret,
        null,
        Cloud);

    private async Task SaveTenantAsync()
    {
        Busy = true;
        try
        {
            var access = TenantAccessPolicy.ParseAssignments(TenantAccessText, Environment.UserName);
            var profile = await _workspace.SaveTenantAsync(TenantDisplayName, BuildAuth(), Environment.UserName, access)
                .ConfigureAwait(true);

            TenantDisplayName = profile.DisplayName;
            TenantAccessText = TenantAccessPolicy.Format(profile.Access);
            TenantProfiles.Clear();
            foreach (var item in await _workspace.LoadTenantProfilesAsync().ConfigureAwait(true))
            {
                TenantProfiles.Add(item);
            }

            SelectedTenant = TenantProfiles.FirstOrDefault(p => p.TenantId == profile.TenantId) ?? profile;
            Status = $"Customer tenant {profile.DisplayName} saved. Activate it to target it in the next assessment.";
        }
        catch (Exception ex)
        {
            Status = $"Tenant save failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task ActivateTenantAsync()
    {
        if (SelectedTenant is null) return;

        Busy = true;
        try
        {
            await _workspace.ActivateTenantAsync(SelectedTenant, Environment.UserName).ConfigureAwait(true);

            TenantId = SelectedTenant.Auth.TenantId;
            ClientId = SelectedTenant.Auth.ClientId;
            Thumbprint = SelectedTenant.Auth.CertificateThumbprint ?? string.Empty;
            AuthMode = SelectedTenant.Auth.Mode;
            Cloud = SelectedTenant.Auth.Cloud;
            ClientSecret = SelectedTenant.Auth.ClientSecret ?? string.Empty;

            Status = $"Activated {SelectedTenant.DisplayName}. The next assessment targets this tenant.";
        }
        catch (Exception ex)
        {
            Status = $"Activation failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task VerifyAuditAsync()
    {
        Busy = true;
        try
        {
            var status = await _auditLog.VerifyAsync().ConfigureAwait(true);
            AuditStatus = status.Message;
        }
        catch (Exception ex)
        {
            AuditStatus = $"Audit verification failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task TestConnectionAsync()
    {
        Busy = true;
        try
        {
            var (ok, message) = await _verifier.VerifyAsync(BuildAuth()).ConfigureAwait(true);
            Status = message;
            if (!ok && AuthMode == AuthMode.ClientSecret)
            {
                Status += " Client secret mode is for lab use only.";
            }
        }
        finally
        {
            Busy = false;
        }
    }
}
