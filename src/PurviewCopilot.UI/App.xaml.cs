using System.Windows;
using System.Windows.Threading;
using PurviewCopilot.Domain;
using PurviewCopilot.UI.Mvvm;
using PurviewCopilot.UI.ViewModels;

namespace PurviewCopilot.UI;

public partial class App : System.Windows.Application
{
    // Async so the first settings read never blocks the dispatcher before the window exists; every
    // exception is caught below, so this is not an unobserved async-void handler.
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => ShowFatal(args.ExceptionObject as Exception);

        // Windows Server 2019 / Windows 10 1809 (build 17763) is the supported floor. The gate also
        // refuses end-of-life releases and editions the .NET 10 desktop runtime does not support.
        var platform = PlatformSupport.Evaluate(WindowsHostInfo.Read());
        if (!platform.IsSupported)
        {
            MessageBox.Show(
                $"{platform.Title}.\n\n{platform.Detail}\n\nPurview Deployment & Governance Assistant requires {PlatformSupport.Describe()}",
                "Unsupported operating system", MessageBoxButton.OK, MessageBoxImage.Stop);
            Shutdown(1);
            return;
        }

        if (platform.Status == PlatformStatus.Warning)
        {
            MessageBox.Show(
                $"{platform.Title}.\n\n{platform.Detail}",
                "Platform support warning", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        try
        {
            var services = AppServices.Create();
            var settings = await services.Store.LoadAsync().ConfigureAwait(true);

            // Before the shell is built, so the first frame already uses the saved theme. A theme
            // problem is reported on the settings page; it must never stop the shell from starting.
            _ = ThemeManager.Apply(settings.Theme);

            var navigation = new NavigationService();

            var pages = new PageViewModel[]
            {
                new DashboardViewModel(services.Workspace, services.Store, services.Store, navigation),
                // Shared mode needs an authenticated ISharedSession. Until IDN-01 supplies interactive
                // Entra sign-in, the desktop runs with no shared session and keeps its local store.
                new AssessmentViewModel(services.Workspace, services.Store, services.Store, services.Clock, navigation),
                new DeploymentViewModel(services.Workspace, services.Store, services.Clock, services.Registry,
                    new DeploymentViewModel.DeploymentServices(
                        services.PhasedDeployment, services.LiveExecutor, services.ObjectBackups, services.Verifier),
                    sharedSession: null, approvers: services.Store),
                new MonitoringViewModel(services.Workspace, services.Store, services.Store, services.Alerts),
                new AuditInsightsViewModel(new Application.Analytics.AuditInsightsWorkspace(services.Store, services.Clock)),
                new ReportsViewModel(services.Workspace),
                new AiAssistantViewModel(services.Copilot, services.Workspace, services.Usage, services.Store),
                new ApproversViewModel(services.Workspace, services.Store, services.Store, services.Clock,
                    new ApproversViewModel.ApprovalCollaboration(services.TenantUserDirectory, services.ApprovalMailer,
                        services.ApprovalInbox, services.Approvers, services.Store)),
                new SettingsViewModel(services.Store,
                    new SettingsViewModel.SettingsServices(services.Certificates, services.Verifier, services.Store,
                        services.KeyVaultFactory, services.AuthProvisioning, services.ProviderTester,
                        services.AdministratorSignIn, new ThemeManager.Controller())),
                new OnboardingViewModel(services.Workspace, services.Store),
                new HelpViewModel(),
                new AboutViewModel()
            };

            var shell = new ShellViewModel(services.Workspace, pages, settings.OnboardingCompleted, navigation);
            var window = new MainWindow { DataContext = shell };
            MainWindow = window;
            // The pages live as long as the shell, so closing the window is the one place the page
            // tokens can be released.
            window.Closed += (_, _) => shell.Dispose();
            window.Show();

            // Awaited so a refresh failure reaches the catch below instead of vanishing into a
            // discarded task that DispatcherUnhandledException can never see.
            await shell.InitializeAsync();
        }
        catch (Exception ex)
        {
            ShowFatal(ex);
            Shutdown(1);
        }
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        MessageBox.Show(
            $"An unexpected error occurred.\n\n{e.Exception.Message}",
            "Purview Deployment & Governance Assistant",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private static void ShowFatal(Exception? exception)
    {
        MessageBox.Show(
            $"Purview Deployment & Governance Assistant could not start.\n\n{exception?.Message}\n\n{exception?.StackTrace}",
            "Startup failure",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
