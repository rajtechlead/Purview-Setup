using System.ComponentModel;
using System.Diagnostics;
using PurviewCopilot.Application.Abstractions;

namespace PurviewCopilot.Infrastructure.Deployment;

/// <summary>
/// Runs a script through Windows PowerShell with a fixed, explicit environment. No shell
/// interpolation is used: each switch is a separate <see cref="ProcessStartInfo.ArgumentList"/>
/// entry, the script is piped on stdin, and output is bounded. A timeout or caller cancellation
/// kills the whole process tree so no child cmdlet keeps running unwatched.
/// </summary>
public sealed class PowerShellRunner : IPowerShellRunner
{
    /// <summary>Per-stream cap; anything beyond it is drained and replaced by a truncation marker.</summary>
    public const int MaxOutputCharacters = 1_048_576;

    private readonly TimeSpan _timeout;

    public PowerShellRunner(TimeSpan? timeout = null) =>
        _timeout = timeout ?? TimeSpan.FromMinutes(10);

    public async Task<PowerShellResult> RunAsync(
        string script,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken cancellationToken = default)
    {
        // An absolute host path keeps a writable working directory or PATH entry out of the launch.
        var startInfo = new ProcessStartInfo(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-NoLogo");
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        // The script arrives on stdin as commands, so it must obey the machine's execution policy.
        // An explicit Bypass is unnecessary and would let a policy-locked host run arbitrary text.
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add("-");

        foreach (var (key, value) in environment)
        {
            startInfo.Environment[key] = value;
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException("Windows PowerShell could not be started.");
        }

        // Start draining before writing so a script that produces output while still reading
        // stdin cannot fill both pipes and deadlock.
        var outputTask = BoundedText.ReadAsync(
            process.StandardOutput, MaxOutputCharacters, CancellationToken.None);
        var errorTask = BoundedText.ReadAsync(
            process.StandardError, MaxOutputCharacters, CancellationToken.None);

        try
        {
            try
            {
                await process.StandardInput.WriteAsync(script.AsMemory(), cancellationToken).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException) when (process.HasExited)
            {
                // The child exited before consuming the script; its stderr and exit code below
                // explain why, so this is not a separate failure.
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_timeout);

            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                KillTree(process);

                // Observe both readers before the process is disposed. A reader still blocked on a
                // closed stream would otherwise fault as an unobserved task.
                var output = await ObserveAsync(outputTask).ConfigureAwait(false);
                await ObserveAsync(errorTask).ConfigureAwait(false);

                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                return new PowerShellResult(
                    -1,
                    output,
                    $"Timed out after {_timeout.TotalMinutes:0} minutes.");
            }

            return new PowerShellResult(
                process.ExitCode,
                await outputTask.ConfigureAwait(false),
                await errorTask.ConfigureAwait(false));
        }
        finally
        {
            KillTree(process);
        }
    }

    /// <summary>Waits for a reader that may fail because its stream was closed; the text is best effort.</summary>
    private static async Task<string> ObserveAsync(Task<string> reader)
    {
        try
        {
            return await reader.ConfigureAwait(false);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>Kills the child and every descendant; safe when it has already exited.</summary>
    private static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Exited between the check and the kill.
        }
        catch (Win32Exception)
        {
            // Already reaped or access denied; nothing further can be done safely.
        }
    }
}
