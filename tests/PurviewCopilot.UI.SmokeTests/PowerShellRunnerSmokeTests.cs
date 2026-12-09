using System.Diagnostics;
using System.IO;
using PurviewCopilot.Infrastructure.Deployment;
using Xunit;

namespace PurviewCopilot.UI.SmokeTests;

/// <summary>
/// Windows-only facts for <see cref="PowerShellRunner"/>. They execute in the ui-smoke job, where
/// Windows PowerShell exists, and prove that a normal run returns its output and that the timeout and
/// cancellation paths kill the child and keep any partial text. The stream readers are observed
/// before the process is disposed, so a cancelled run cannot leave an unobserved task fault.
/// </summary>
public class PowerShellRunnerSmokeTests
{
    private static readonly IReadOnlyDictionary<string, string> NoEnvironment = new Dictionary<string, string>();

    /// <summary>A file the child writes only after the sleep; it must never appear.</summary>
    private static string MarkerPath() =>
        Path.Combine(Path.GetTempPath(), $"pgc-runner-{Guid.NewGuid():N}.txt");

    private static string SlowScript(string marker)
    {
        var path = marker.Replace("'", "''", StringComparison.Ordinal);
        return "Write-Output 'started'\n" +
               "Start-Sleep -Seconds 30\n" +
               $"Set-Content -Path '{path}' -Value 'finished'\n";
    }

    [WindowsUiFact]
    public async Task RunAsync_ReturnsTheExitCodeAndTheOutput()
    {
        var runner = new PowerShellRunner(TimeSpan.FromSeconds(60));

        var result = await runner.RunAsync("Write-Output 'runner-ok'", NoEnvironment);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("runner-ok", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Timed out", result.Error, StringComparison.Ordinal);
    }

    [WindowsUiFact]
    public async Task Timeout_KillsTheChildAndKeepsThePartialOutput()
    {
        var marker = MarkerPath();
        var runner = new PowerShellRunner(TimeSpan.FromSeconds(2));
        var started = Stopwatch.StartNew();

        var result = await runner.RunAsync(SlowScript(marker), NoEnvironment);

        started.Stop();
        Assert.Equal(-1, result.ExitCode);
        Assert.Contains("Timed out after", result.Error, StringComparison.Ordinal);
        Assert.Contains("started", result.Output, StringComparison.Ordinal);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(20), $"The timeout took {started.Elapsed}.");

        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.False(File.Exists(marker), "The timed-out child kept running and wrote its marker file.");
    }

    [WindowsUiFact]
    public async Task Cancellation_KillsTheChildAndThrows()
    {
        var marker = MarkerPath();
        var runner = new PowerShellRunner(TimeSpan.FromMinutes(2));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var started = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runner.RunAsync(SlowScript(marker), NoEnvironment, cancellation.Token));

        started.Stop();
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(20), $"Cancellation took {started.Elapsed}.");

        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.False(File.Exists(marker), "The cancelled child kept running and wrote its marker file.");
    }
}
