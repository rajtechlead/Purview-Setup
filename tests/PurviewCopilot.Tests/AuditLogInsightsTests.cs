using PurviewCopilot.Application.Analytics;
using Xunit;

namespace PurviewCopilot.Tests;

public class AuditLogInsightsTests
{
    private static AuditEvent Event(string user, string operation, string at, string ip = "203.0.113.10") =>
        new(DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture),
            user, operation, "SharePoint", ip, "Browser", "item-1");

    [Fact]
    public void CsvParsingHandlesQuotedCommasAndSkipsUnreadableRows()
    {
        const string csv = """
            CreationDate,UserIds,Operations,Workload,ClientIP,UserAgent,ObjectId
            2026-11-01 10:00:00,alice@contoso.com,FileDownloaded,SharePoint,203.0.113.5,Browser,"report, final.xlsx"
            not-a-date,bob@contoso.com,FileAccessed,SharePoint,203.0.113.6,Browser,doc.docx
            2026-11-01 11:00:00,bob@contoso.com,New-InboxRule,Exchange,203.0.113.6,Outlook,inbox
            """;

        var events = AuditLogReader.ParseCsv(csv);

        Assert.Equal(2, events.Count);
        Assert.Equal("report, final.xlsx", events[0].ObjectId);
        Assert.Equal("alice@contoso.com", events[0].User);
    }

    [Fact]
    public void JsonParsingAcceptsGraphStyleValueArrays()
    {
        const string json = """
            {"value":[
              {"creationDate":"2026-11-01T10:00:00Z","userIds":["alice@contoso.com"],"operations":"FileDownloaded","clientIP":"203.0.113.5"},
              {"creationDate":"2026-11-01T11:00:00Z","userId":"bob@contoso.com","operation":"FileAccessed"},
              {"createdDateTime":"2026-11-01T12:00:00Z","userPrincipalName":"carol@contoso.com","operation":"New-InboxRule","clientIP":"203.0.113.7"}
            ]}
            """;

        var events = AuditLogReader.Parse(json);

        Assert.Equal(3, events.Count);
        Assert.Equal("alice@contoso.com", events[0].User);
        Assert.Equal("bob@contoso.com", events[1].User);
        Assert.Equal("carol@contoso.com", events[2].User);
        Assert.Equal("203.0.113.7", events[2].ClientIp);
    }

    [Fact]
    public void ExportedCsvAndGraphJsonProduceTheSameOfflineReport()
    {
        var csv = Path.Combine(Path.GetTempPath(), $"pgc-audit-{Guid.NewGuid():N}.csv");
        var json = Path.Combine(Path.GetTempPath(), $"pgc-audit-{Guid.NewGuid():N}.json");

        File.WriteAllText(csv, """
            CreationDate,UserIds,Operations,Workload,ClientIP,UserAgent,ObjectId
            2026-11-01 10:00:00,alice@contoso.com,FileDownloaded,SharePoint,203.0.113.5,Browser,report.xlsx
            2026-11-01 10:05:00,alice@contoso.com,FileDownloaded,SharePoint,203.0.113.5,Browser,report.xlsx
            2026-11-01 10:10:00,alice@contoso.com,FileDownloaded,SharePoint,203.0.113.5,Browser,report.xlsx
            2026-11-01 22:30:00,bob@contoso.com,New-InboxRule,Exchange,203.0.113.9,Outlook,inbox
            """);
        File.WriteAllText(json, """
            {"value":[
              {"createdDateTime":"2026-11-01T10:00:00Z","userPrincipalName":"alice@contoso.com","operation":"FileDownloaded","workload":"SharePoint","clientIP":"203.0.113.5","userAgent":"Browser","objectId":"report.xlsx"},
              {"createdDateTime":"2026-11-01T10:05:00Z","userPrincipalName":"alice@contoso.com","operation":"FileDownloaded","workload":"SharePoint","clientIP":"203.0.113.5","userAgent":"Browser","objectId":"report.xlsx"},
              {"createdDateTime":"2026-11-01T10:10:00Z","userPrincipalName":"alice@contoso.com","operation":"FileDownloaded","workload":"SharePoint","clientIP":"203.0.113.5","userAgent":"Browser","objectId":"report.xlsx"},
              {"createdDateTime":"2026-11-01T22:30:00Z","userPrincipalName":"bob@contoso.com","operation":"New-InboxRule","workload":"Exchange","clientIP":"203.0.113.9","userAgent":"Outlook","objectId":"inbox"}
            ]}
            """);

        try
        {
            var fromCsv = AuditLogInsights.Analyze(AuditLogReader.ReadFile(csv), new AuditInsightOptions(BulkDownloadThreshold: 3));
            var fromJson = AuditLogInsights.Analyze(AuditLogReader.ReadFile(json), new AuditInsightOptions(BulkDownloadThreshold: 3));

            Assert.Equal(4, fromCsv.EventCount);
            Assert.Equal(fromCsv.EventCount, fromJson.EventCount);
            Assert.Equal(2, fromJson.UserCount);
            Assert.Equal(2, fromJson.IpAddressCount);
            Assert.Equal("alice@contoso.com", fromJson.TopUsers[0].Key);
            Assert.Equal(3, fromJson.TopUsers[0].Value);
            Assert.Equal(fromCsv.Findings.Count, fromJson.Findings.Count);
            Assert.Contains(fromJson.Findings, f => f.Title == "Bulk download activity");
            Assert.Contains(fromJson.Findings, f => f.Title == "Sensitive administrative operations");
        }
        finally
        {
            TempDirectory.DeleteFile(csv);
            TempDirectory.DeleteFile(json);
        }
    }

    [Fact]
    public void BulkDownloadsWithinTheWindowProduceAHighFinding()
    {
        var start = DateTimeOffset.Parse("2026-11-01T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var events = Enumerable.Range(0, 25)
            .Select(i => new AuditEvent(start.AddMinutes(i), "alice@contoso.com", "FileDownloaded",
                "SharePoint", "203.0.113.5", "Browser", $"file-{i}.docx"))
            .ToList();

        var report = AuditLogInsights.Analyze(events, new AuditInsightOptions(BulkDownloadThreshold: 20));

        var finding = Assert.Single(report.Findings);
        Assert.Equal("High", finding.Severity);
        Assert.Contains("alice@contoso.com", finding.Detail);
        Assert.Equal(25, report.EventCount);
        Assert.Equal(1, report.UserCount);
    }

    [Fact]
    public void SpreadOutDownloadsDoNotTripTheBulkRule()
    {
        var start = DateTimeOffset.Parse("2026-11-01T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var events = Enumerable.Range(0, 25)
            .Select(i => new AuditEvent(start.AddMinutes(i * 10), "alice@contoso.com", "FileDownloaded",
                "SharePoint", "203.0.113.5", "Browser", $"file-{i}.docx"))
            .ToList();

        var report = AuditLogInsights.Analyze(events, new AuditInsightOptions(BulkDownloadThreshold: 20));

        Assert.DoesNotContain(report.Findings, f => f.Title == "Bulk download activity");
    }

    [Fact]
    public void AfterHoursAndSensitiveAdministrationAreFlagged()
    {
        var events = new[]
        {
            Event("alice@contoso.com", "New-InboxRule", "2026-11-01T23:30:00Z"),
            Event("bob@contoso.com", "FileAccessed", "2026-11-01T12:00:00Z")
        };

        var report = AuditLogInsights.Analyze(events);

        Assert.Contains(report.Findings, f => f.Title == "Activity outside business hours" && f.Severity == "Medium");
        Assert.Contains(report.Findings, f => f.Title == "Sensitive administrative operations");
    }

    [Fact]
    public void MarkdownReportStatesTheOfflineBoundaryAndCounts()
    {
        var report = AuditLogInsights.Analyze(new[] { Event("alice@contoso.com", "FileAccessed", "2026-11-01T12:00:00Z") });

        var markdown = AuditLogInsights.RenderMarkdown(report);

        Assert.Contains("Offline analysis", markdown, StringComparison.Ordinal);
        Assert.Contains("| Events | 1 |", markdown, StringComparison.Ordinal);
        Assert.Contains("Top operations", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyLogProducesAnEmptyReportWithoutFindings()
    {
        var report = AuditLogInsights.Analyze(Array.Empty<AuditEvent>());

        Assert.Equal(0, report.EventCount);
        Assert.Empty(report.Findings);
        Assert.Null(report.FirstEvent);
    }
}
