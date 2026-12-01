using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Discovery;
using Xunit;

namespace PurviewCopilot.Tests;

public class SecureCodingTests
{
    private static readonly Regex CmdletPattern = new(@"\b([A-Z][A-Za-z]+-[A-Za-z0-9]+)\b");

    [Fact]
    public void CollectorScript_OnlyUsesReadOnlyAndConnectionCmdlets()
    {
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Add-Error", "Connect-IPPSSession", "ConvertTo-Json", "Disconnect-ExchangeOnline",
            "Import-Module", "Out-Null", "Set-Content", "Where-Object"
        };

        var unexpected = CmdletPattern.Matches(CompliancePowerShellCollector.Script)
            .Select(match => match.Groups[1].Value)
            .Where(name => !name.StartsWith("Get-", StringComparison.OrdinalIgnoreCase))
            .Where(name => !allowed.Contains(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.True(unexpected.Length == 0, $"Unexpected cmdlets in the collector: {string.Join(", ", unexpected)}");
        Assert.Contains("Set-Content -Path $OutputPath", CompliancePowerShellCollector.Script, StringComparison.Ordinal);
    }

    [Fact]
    public void CollectorScript_ContainsNoTenantMutationCommand()
    {
        var forbidden = new Regex(
            @"\b(?:Set|New|Remove|Enable|Disable|Update|Grant|Revoke|Clear|Reset|Restore)-" +
            @"(?:Label|LabelPolicy|AutoSensitivityLabelRule|DlpCompliancePolicy|DlpComplianceRule|" +
            @"RetentionCompliancePolicy|RetentionComplianceRule|ComplianceTag|AdminAuditLogConfig|" +
            @"UnifiedAuditLogRetentionPolicy|ProtectionAlert|InsiderRiskPolicy|SupervisoryReviewPolicyV2|" +
            @"ComplianceCase)\b",
            RegexOptions.IgnoreCase);

        var match = forbidden.Match(CompliancePowerShellCollector.Script);
        Assert.False(match.Success, $"The collector contains a tenant-mutating command: {match.Value}");
    }

    [Fact]
    public void CollectorScript_CoversEveryDiscoveryArea()
    {
        var required = new[]
        {
            "Get-Label", "Get-LabelPolicy", "Get-AutoSensitivityLabelRule",
            "Get-DlpCompliancePolicy", "Get-RetentionCompliancePolicy", "Get-ComplianceTag",
            "Get-AdminAuditLogConfig", "Get-UnifiedAuditLogRetentionPolicy", "Get-ProtectionAlert",
            "Get-InsiderRiskPolicy", "Get-SupervisoryReviewPolicyV2", "Get-ComplianceCase"
        };

        foreach (var cmdlet in required)
        {
            Assert.Contains(cmdlet, CompliancePowerShellCollector.Script, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CollectorScript_AuthenticatesWithACertificateOnly()
    {
        var script = CompliancePowerShellCollector.Script;

        Assert.Contains("CertificateThumbprint = $Thumbprint", script, StringComparison.Ordinal);
        Assert.DoesNotContain("ClientSecret", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("-Credential", script, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Store_ParameterisesUserSuppliedValues()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-sql-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var store = new SqliteStore(directory);
            var usage = (IAiUsageStore)store;
            const string hostile = "o'brien; DROP TABLE ai_usage;--";

            await usage.RecordAsync(new AiUsageRecord(
                Guid.NewGuid(), hostile, "model", 10, 5, 0.001, true, null, DateTimeOffset.UtcNow));

            var listed = await usage.ListAsync(hostile, 10);

            Assert.Equal(hostile, Assert.Single(listed).ProviderId);
            Assert.Equal(1, (await usage.GetTotalsAsync()).Requests);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void DataAccess_NeverInterpolatesSql()
    {
        var dataDirectory = Path.Combine(FindRepositoryRoot(), "src");
        var interpolated = Directory.GetFiles(dataDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(file => file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) == false
                           && file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) == false)
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (File: file, Line: index + 1, Text: line)))
            .Where(entry => Regex.IsMatch(entry.Text, @"CommandText\s*\+?=\s*\$""" ))
            .Select(entry => $"{Path.GetFileName(entry.File)}:{entry.Line}")
            .ToArray();

        Assert.True(interpolated.Length == 0,
            $"SQL must use parameters, not interpolation: {string.Join(", ", interpolated)}");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
