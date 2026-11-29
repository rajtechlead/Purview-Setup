using System.Diagnostics;
using System.Text.Json;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// Exercises the actual CLI rollback path, not just the rehearsal library: write a real backup and
/// plan, run `pgc rollback-rehearse`, and assert the process proves restoration and exits zero.
/// </summary>
public class RollbackRehearsalCliTests
{
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    [Fact]
    public void CliRehearsesAStoredBackupThroughTheProductPath()
    {
        var root = Root();
        var cli = Path.Combine(root, "src", "PurviewCopilot.Cli", "bin", "Release", "net10.0-windows", "pgc.dll");
        Assert.True(File.Exists(cli), $"CLI assembly not found at {cli}; build the solution in Release first.");

        var tenant = "contoso.onmicrosoft.com";
        var target = "Purview/SensitivityLabels/lbl-1";
        var before = "{\"name\":\"Confidential\",\"enabled\":true}";
        var after = "{\"name\":\"Confidential\",\"enabled\":false}";
        var operation = new ChangeOperation(
            "lbl-1", ModuleKey.SensitivityLabels, OperationAction.Update, target,
            $"{{\"before\":{before},\"after\":{after}}}", false, true, Reversibility.Restorable);
        var plan = new ChangePlan(
            Guid.NewGuid(), tenant, DeploymentMode.GuidedDeployment, "Rehearsal",
            Array.Empty<string>(), new[] { operation },
            new ChangeImpact("", "", "", "", "", "", "", Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>()),
            new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero), "alice", true);
        var payload = JsonSerializer.Serialize(new
        {
            snapshot = new { tenantId = tenant },
            operations = new[] { operation },
            capturedUtc = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero)
        });
        var backup = new ConfigurationBackup(
            Guid.NewGuid(), tenant, "pre-phase/x", "1.0", payload,
            new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero), "alice");

        var directory = Path.Combine(Path.GetTempPath(), "pgc-rehearsal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var backupPath = Path.Combine(directory, "backup.json");
            var planPath = Path.Combine(directory, "plan.json");
            var reportPath = Path.Combine(directory, "rehearsal.json");
            File.WriteAllText(backupPath, JsonSerializer.Serialize(backup));
            File.WriteAllText(planPath, JsonSerializer.Serialize(plan));

            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            start.ArgumentList.Add(cli);
            start.ArgumentList.Add("rollback-rehearse");
            start.ArgumentList.Add("--backup");
            start.ArgumentList.Add(backupPath);
            start.ArgumentList.Add("--plan");
            start.ArgumentList.Add(planPath);
            start.ArgumentList.Add("--out");
            start.ArgumentList.Add(reportPath);

            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the CLI.");
            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit(30_000);

            Assert.True(process.HasExited, "The rollback rehearsal CLI did not finish.");
            Assert.True(process.ExitCode == 0, $"Exit {process.ExitCode}.{Environment.NewLine}{output}{Environment.NewLine}{error}");
            Assert.Contains("Rehearsed   : yes", output, StringComparison.Ordinal);
            Assert.True(File.Exists(reportPath), "The CLI did not write the rehearsal report.");
            using var report = JsonDocument.Parse(File.ReadAllText(reportPath));
            Assert.True(report.RootElement.GetProperty("Rehearsed").GetBoolean());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
