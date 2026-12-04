using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace PurviewCopilot.UI.SmokeTests;

/// <summary>
/// Runs WPF on one dedicated STA thread and loads the application resources (theme, converters and
/// page templates) so a view can be measured and exercised exactly as the shell would. On a
/// non-Windows host it does nothing; the tests themselves are skipped there.
/// </summary>
public sealed class WpfUiFixture : IDisposable
{
    private Dispatcher? _dispatcher;

    public WpfUiFixture()
    {
        if (!OperatingSystem.IsWindows()) return;

        using var ready = new ManualResetEventSlim();
        Exception? startupError = null;
        var thread = new Thread(() =>
        {
            try
            {
                // ResourceAssembly is fixed before this runs and cannot be reassigned; App.xaml
                // loads its theme through an absolute component URI instead, so the resources
                // resolve against the UI assembly even though the test host is the entry assembly.
                var app = new App();
                app.InitializeComponent();
                _dispatcher = Dispatcher.CurrentDispatcher;
            }
            catch (Exception exception)
            {
                startupError = exception;
            }
            finally
            {
                ready.Set();
            }

            if (_dispatcher is not null) Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "WPF smoke UI"
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        if (!ready.Wait(TimeSpan.FromSeconds(60)))
            throw new InvalidOperationException("The WPF dispatcher did not start within 60 seconds.");

        if (startupError is not null)
            throw new InvalidOperationException("The WPF application could not start for the smoke tests.", startupError);

        if (_dispatcher is null)
            throw new InvalidOperationException("The WPF dispatcher was not created.");
    }

    /// <summary>Runs the action on the UI thread and rethrows whatever it threw with its stack.</summary>
    public void Run(Action action)
    {
        if (_dispatcher is null)
            throw new InvalidOperationException("WPF is only available on Windows.");

        Exception? failure = null;
        _dispatcher.Invoke(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });

        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    public void Dispose() => _dispatcher?.InvokeShutdown();
}

[CollectionDefinition(Name)]
public sealed class WpfUiCollection : ICollectionFixture<WpfUiFixture>
{
    public const string Name = "wpf-ui";
}

/// <summary>Skips on a non-Windows host, where WPF cannot be loaded at all.</summary>
public sealed class WindowsUiFactAttribute : FactAttribute
{
    public WindowsUiFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Windows-only: the WPF smoke tests need a Windows desktop session.";
        }
    }
}
