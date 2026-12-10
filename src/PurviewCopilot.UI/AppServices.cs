using System.IO;
using System.Net.Http;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Ai;
using PurviewCopilot.Application.Approvals;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Monitoring;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Reporting;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Ai;
using PurviewCopilot.Infrastructure.Approvals;
using PurviewCopilot.Infrastructure.Auth;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Deployment;
using PurviewCopilot.Infrastructure.Discovery;

namespace PurviewCopilot.UI;

/// <summary>
/// Explicit composition root. Manual wiring keeps startup obvious and avoids a container in a
/// desktop app where the graph of services is small and fixed.
/// </summary>
public sealed class AppServices
{
    /// <summary>Every service the shell wires at start-up, so the constructor stays short.</summary>
    private sealed record Dependencies(
        GovernanceWorkspace Workspace,
        SqliteStore Store,
        ICertificateService Certificates,
        CopilotService Copilot,
        IAiUsageStore Usage,
        ConnectionVerifier Verifier,
        AuthenticationProvisioningService AuthProvisioning,
        AiProviderConnectionTester ProviderTester,
        IAdministratorSignIn AdministratorSignIn,
        ModuleRegistry Registry,
        PhasedDeploymentService PhasedDeployment,
        ILiveDeploymentExecutor LiveExecutor,
        ObjectBackupService ObjectBackups,
        Func<string, AuthConfiguration, IKeyVaultCertificateStore> KeyVaultFactory,
        AlertNotifier Alerts,
        ITenantUserDirectory TenantUserDirectory,
        IApprovalMailer ApprovalMailer,
        IApprovalInbox ApprovalInbox,
        ApproverWorkflow Approvers,
        IClock Clock);

    private AppServices(Dependencies services)
    {
        Workspace = services.Workspace;
        Store = services.Store;
        Certificates = services.Certificates;
        Copilot = services.Copilot;
        Usage = services.Usage;
        Verifier = services.Verifier;
        AuthProvisioning = services.AuthProvisioning;
        ProviderTester = services.ProviderTester;
        AdministratorSignIn = services.AdministratorSignIn;
        Registry = services.Registry;
        PhasedDeployment = services.PhasedDeployment;
        LiveExecutor = services.LiveExecutor;
        ObjectBackups = services.ObjectBackups;
        KeyVaultFactory = services.KeyVaultFactory;
        Alerts = services.Alerts;
        TenantUserDirectory = services.TenantUserDirectory;
        ApprovalMailer = services.ApprovalMailer;
        ApprovalInbox = services.ApprovalInbox;
        Approvers = services.Approvers;
        Clock = services.Clock;
    }

    public GovernanceWorkspace Workspace { get; }
    public SqliteStore Store { get; }
    public ICertificateService Certificates { get; }
    public CopilotService Copilot { get; }
    public IAiUsageStore Usage { get; }
    public ConnectionVerifier Verifier { get; }
    public AuthenticationProvisioningService AuthProvisioning { get; }
    public AiProviderConnectionTester ProviderTester { get; }
    public IAdministratorSignIn AdministratorSignIn { get; }
    public ModuleRegistry Registry { get; }
    public PhasedDeploymentService PhasedDeployment { get; }
    public ILiveDeploymentExecutor LiveExecutor { get; }
    public ObjectBackupService ObjectBackups { get; }
    public Func<string, AuthConfiguration, IKeyVaultCertificateStore> KeyVaultFactory { get; }
    public AlertNotifier Alerts { get; }
    public ITenantUserDirectory TenantUserDirectory { get; }
    public IApprovalMailer ApprovalMailer { get; }
    public IApprovalInbox ApprovalInbox { get; }
    public ApproverWorkflow Approvers { get; }
    public IClock Clock { get; }

    public static AppServices Create()
    {
        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PurviewGovernanceCopilot");

        Directory.CreateDirectory(dataDirectory);

        var clock = new SystemClock();
        var store = new SqliteStore(dataDirectory);
        var certificates = new WindowsCertificateService();
        var tokens = new EntraTokenProvider(certificates);
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        var alerts = new AlertNotifier(http);
        Func<string, AuthConfiguration, IKeyVaultCertificateStore> keyVault = (uri, auth) =>
            new KeyVaultCertificateStore(uri, http, tokens.CreateCredential(auth));

        var collector = new CompositeTenantCollector(
            GraphCollectorFactory.Create(tokens, http),
            new CompliancePowerShellCollector(Path.Combine(dataDirectory, "scripts")));

        var pluginDirectory = Path.Combine(dataDirectory, "plugins");
        Directory.CreateDirectory(pluginDirectory);
        var plugins = PluginModuleLoader.Load(pluginDirectory);
        var registry = new ModuleRegistry(plugins.Modules);
        var assessment = new AssessmentService(collector, registry, store, store, clock);
        var planBuilder = new ChangePlanBuilder(clock);
        var backups = new BackupService(store, clock);
        var executor = new ChangeExecutor(allowLiveExecution: false);
        var phasedDeployment = new PhasedDeploymentService(executor, backups, store, clock);
        var runner = new PowerShellRunner();
        var liveExecutor = new PowerShellDeploymentExecutor(runner, allowLiveExecution: false);
        var objectBackups = new ObjectBackupService(runner, backups, clock);

        var exporters = new IReportExporter[]
        {
            new HtmlReportExporter(),
            new JsonReportExporter(),
            new CsvReportExporter(),
            new MarkdownReportExporter(),
            new PdfReportExporter(),
            new DocxReportExporter(),
            new XlsxReportExporter()
        };

        // One store owns the database file; Settings and every workspace port share it so no
        // second connection pool or handle competes with the first.
        var providerFactory = new AiProviderFactory(http, new EnvironmentSecretResolver());
        var orchestrator = new AiFailoverOrchestrator(providerFactory, store, clock);
        var providerTester = new AiProviderConnectionTester(providerFactory);

        var copilot = new CopilotService(orchestrator, store, store, clock);

        var workspace = new GovernanceWorkspace(
            collector, assessment, planBuilder, backups, store, store, store,
            exporters, store, executor, store, clock);

        var verifier = new ConnectionVerifier(tokens, http);
        var provisioner = new GraphAuthenticationProvisioner(tokens, verifier, http);
        var authProvisioning = new AuthenticationProvisioningService(provisioner, certificates, store, clock);

        var tenantUserDirectory = new GraphTenantUserDirectory(tokens, http);
        var approvalMailer = new GraphApprovalMailer(tokens, http);
        var approvalInbox = new GraphApprovalInbox(tokens, http);
        var approvers = new ApproverWorkflow(store, store, clock, store);

        return new AppServices(new Dependencies(
            workspace, store, certificates, copilot, store, verifier, authProvisioning, providerTester,
            new EntraInteractiveSignIn(http),
            registry, phasedDeployment, liveExecutor, objectBackups, keyVault, alerts,
            tenantUserDirectory, approvalMailer, approvalInbox, approvers, clock));
    }
}
