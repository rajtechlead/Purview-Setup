using System.Diagnostics;
using System.Globalization;
using System.IO;
using PurviewCopilot.Infrastructure.Deployment;
using Xunit;

namespace PurviewCopilot.UI.SmokeTests;

/// <summary>
/// Windows-only facts for <see cref="PowerShellRunner"/>. They execute in the ui-smoke job, where
/// Windows PowerShell exists. A normal run must return its output; a timeout and a cancellation must
/// return or throw quickly and leave no surviving child, which the process id proves. The stream
/// readers are observed before the process is disposed, so a cancelled run cannot fault unseen.
/// </summary>
public class PowerShellRunnerSmokeTests
{
    private static readonly IReadOnlyDictionary<string, string> NoEnvironment = new Dictionary<string, string>();

    private static string TempPath(string prefix) =>
        Path.Combine(Path.GetTempPath(), $"pgc-runner-{prefix}-{Guid.NewGuid():N}.txt");

    /// <summary>Records the child's process id, then sleeps long enough to be killed first.</summary>
    private static string SlowScript(string idFile) =>
        $"$PID | Set-Content -Path '{Quote(idFile)}'\n" +
        "Start-Sleep -Seconds 60\n";

    private static string Quote(string path) => path.Replace("'", "''", StringComparison.Ordinal);

    /// <summary>
    /// Fails unless the process the child recorded has ended. A surviving child keeps running, so
    /// WaitForExit returns false and the fact fails; an id the system no longer knows is also proof.
    /// </summary>
    private static void AssertChildWasKilled(string idFile)
    {
        Assert.True(File.Exists(idFile), "The child never recorded its process id, so it did not start.");
        var processId = int.Parse(File.ReadAllText(idFile).Trim(), CultureInfo.InvariantCulture);

        try
        {
            using var child = Process.GetProcessById(processId);
            Assert.True(child.WaitForExit(TimeSpan.FromSeconds(5)),
                $"Child process {processId} is still running after the runner returned.");
        }
        catch (ArgumentException)
        {
            // No process with that id: it was killed and reaped.
        }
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
    public async Task Timeout_KillsTheChildAndReportsTheTimeout()
    {
        var idFile = TempPath("timeout");
        var runner = new PowerShellRunner(TimeSpan.FromSeconds(10));
        var started = Stopwatch.StartNew();

        try
        {
            var result = await runner.RunAsync(SlowScript(idFile), NoEnvironment);

            started.Stop();
            Assert.Equal(-1, result.ExitCode);
            Assert.Contains("Timed out after", result.Error, StringComparison.Ordinal);
            Assert.True(started.Elapsed < TimeSpan.FromSeconds(30), $"The timeout took {started.Elapsed}.");
            AssertChildWasKilled(idFile);
        }
        finally
        {
            File.Delete(idFile);
        }
    }

    [WindowsUiFact]
    public async Task Cancellation_KillsTheChildAndThrows()
    {
        var idFile = TempPath("cancel");
        var runner = new PowerShellRunner(TimeSpan.FromMinutes(2));
        // Five seconds leaves room for a cold PowerShell start before the cancel lands.
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var started = Stopwatch.StartNew();

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                runner.RunAsync(SlowScript(idFile), NoEnvironment, cancellation.Token));

            started.Stop();
            Assert.True(started.Elapsed < TimeSpan.FromSeconds(30), $"Cancellation took {started.Elapsed}.");
            AssertChildWasKilled(idFile);
        }
        finally
        {
            File.Delete(idFile);
        }
    }
}
