using System.Globalization;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Analytics;
using Xunit;

namespace PurviewCopilot.Tests;

public class AuditInsightsWorkspaceTests
{
    private static AuditEvent Event(string user, string operation, string at, string ip = "203.0.113.10",
        string workload = "SharePoint", string objectId = "item-1") =>
        new(DateTimeOffset.Parse(at, CultureInfo.InvariantCulture), user, operation, workload, ip,
            "Browser", objectId);

    private static string TempFile(string extension, string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pgc-audit-{Guid.NewGuid():N}{extension}");
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public async Task CsvPreviewDetectsColumnsAndMapsCustomHeadersOnImport()
    {
        var path = TempFile(".csv", """
            When,Actor,Activity,Service,Address,Agent,Item
            2026-11-01 10:00:00,alice@contoso.com,FileDownloaded,SharePoint,203.0.113.5,Browser,"report, final.xlsx"
            2026-11-01 10:01:00,bob@contoso.com,New-InboxRule,Exchange,203.0.113.6,Outlook,inbox
            """);

        try
        {
            var preview = await AuditLogImporter.PreviewAsync(path);
            Assert.Equal(AuditFileFormat.Csv, preview.Format);
            Assert.Equal(7, preview.Columns.Count);
            Assert.Null(preview.Mapping);

            var mapping = new AuditColumnMapping("When", "Actor", "Activity", "Service", "Address", "Agent", "Item");
            var events = await AuditLogImporter.ImportAsync(path, mapping);

            Assert.Equal(2, events.Count);
            Assert.Equal("alice@contoso.com", events[0].User);
            Assert.Equal("report, final.xlsx", events[0].ObjectId);
            Assert.Equal("New-InboxRule", events[1].Operation);
        }
        finally
        {
            TempDirectory.DeleteFile(path);
        }
    }

    [Fact]
    public async Task StandardCsvPreviewIncludesSampleAndImportStreamsEveryRow()
    {
        var rows = new List<string> { "CreationDate,UserIds,Operations,Workload,ClientIP,UserAgent,ObjectId" };
        for (var i = 0; i < 12_000; i++)
        {
            rows.Add($"2026-11-01 10:{i % 60:00}:00,user{i % 7}@contoso.com,FileAccessed,SharePoint,203.0.113.{i % 250},Browser,item-{i}");
        }

        var path = TempFile(".csv", string.Join(Environment.NewLine, rows));

        try
        {
            var preview = await AuditLogImporter.PreviewAsync(path);
            Assert.NotNull(preview.Mapping);
            Assert.Equal(AuditLogImporter.PreviewLimit, preview.Sample.Count);
            Assert.Contains("CreationDate", preview.Mapping!.CreationDateColumn);

            var reports = new List<AuditImportProgress>();
            var events = await AuditLogImporter.ImportAsync(
                path, progress: new Progress<AuditImportProgress>(reports.Add));

            Assert.Equal(12_000, events.Count);
            Assert.Contains(events, e => e.ObjectId == "item-11999");
        }
        finally
        {
            TempDirectory.DeleteFile(path);
        }
    }

    [Fact]
    public async Task JsonStreamingHandlesBothRootArraysAndGraphValueWrappers()
    {
        var arrayPath = TempFile(".json", """
            [
              {"creationDate":"2026-11-01T10:00:00Z","userIds":["alice@contoso.com"],"operations":"FileDownloaded","clientIP":"203.0.113.5"},
              {"creationDate":"2026-11-01T11:00:00Z","userId":"bob@contoso.com","operation":"FileAccessed"}
            ]
            """);
        var wrappedPath = TempFile(".json", """
            {"value":[
              {"creationDate":"2026-11-01T10:00:00Z","userIds":["alice@contoso.com"],"operations":"FileDownloaded"},
              {"creationDate":"2026-11-01T11:00:00Z","userId":"bob@contoso.com","operation":"FileAccessed"}
            ]}
            """);

        try
        {
            var array = await AuditLogImporter.ImportAsync(arrayPath);
            var wrapped = await AuditLogImporter.ImportAsync(wrappedPath);
            var preview = await AuditLogImporter.PreviewAsync(wrappedPath);

            Assert.Equal(2, array.Count);
            Assert.Equal(2, wrapped.Count);
            Assert.Equal(2, preview.Sample.Count);
            Assert.Equal(AuditFileFormat.Json, preview.Format);
        }
        finally
        {
            TempDirectory.DeleteFile(arrayPath);
            TempDirectory.DeleteFile(wrappedPath);
        }
    }

    [Fact]
    public async Task ImportPersistsHistoryAndCanBeLoadedAndDeleted()
    {
        var path = TempFile(".csv", """
            CreationDate,UserIds,Operations
            2026-11-01 10:00:00,alice@contoso.com,FileDownloaded
            2026-11-01 23:30:00,bob@contoso.com,New-InboxRule
            """);
        var store = new InMemoryStore();
        var workspace = new AuditInsightsWorkspace(store, new FixedClock());

        try
        {
            var import = await workspace.ImportAsync(path, null, "tester");

            Assert.Equal(2, import.Events.Count);
            Assert.Equal(2, import.Report.Findings.Count);
            Assert.Single(await workspace.HistoryAsync());
            Assert.Equal(import.Id, (await workspace.LoadAsync(import.Id))!.Id);

            await workspace.DeleteAsync(import.Id);
            Assert.Empty(await workspace.HistoryAsync());
        }
        finally
        {
            TempDirectory.DeleteFile(path);
        }
    }

    [Fact]
    public void FiltersCombineTextUserOperationWorkloadAndDateRange()
    {
        var events = new[]
        {
            Event("alice@contoso.com", "FileDownloaded", "2026-11-01T10:00:00Z", "203.0.113.5", "SharePoint", "finance.xlsx"),
            Event("alice@contoso.com", "New-InboxRule", "2026-11-01T23:30:00Z", "198.51.100.9", "Exchange", "inbox"),
            Event("bob@contoso.com", "FileAccessed", "2026-11-02T12:00:00Z", "203.0.113.7", "SharePoint", "hr.docx")
        };

        var filter = new AuditEventFilter(
            Text: "finance", User: "alice", Operation: "download", Workload: "share",
            From: DateTimeOffset.Parse("2026-11-01T00:00:00Z"), To: DateTimeOffset.Parse("2026-11-01T12:00:00Z"));

        var result = filter.Apply(events);

        var match = Assert.Single(result);
        Assert.Equal("finance.xlsx", match.ObjectId);
        Assert.Contains("finance", filter.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void DrillDownFiltersByFindingUserAfterHoursAndSensitiveOperations()
    {
        var events = new[]
        {
            Event("alice@contoso.com", "FileDownloaded", "2026-11-01T10:00:00Z"),
            Event("alice@contoso.com", "New-InboxRule", "2026-11-01T23:30:00Z"),
            Event("bob@contoso.com", "FileAccessed", "2026-11-02T12:00:00Z")
        };

        var report = AuditLogInsights.Analyze(events, new AuditInsightOptions(BulkDownloadThreshold: 1));
        var bulk = AuditEventFilter.ForDrillDown(report.Findings.Single(f => f.DrillDown == "alice@contoso.com"));
        var afterHours = AuditEventFilter.ForDrillDown(report.Findings.Single(f => f.DrillDown == "after-hours"));
        var sensitive = AuditEventFilter.ForDrillDown(report.Findings.Single(f => f.DrillDown == "sensitive"));

        Assert.Equal(2, bulk.Apply(events).Count);
        Assert.Single(afterHours.Apply(events));
        Assert.Single(sensitive.Apply(events));
        Assert.Contains(AuditInsightsWorkspace.Analyze(events, sensitive).Findings, f => f.DrillDown == "sensitive");
    }

    [Fact]
    public void ExportCsvQuotesFieldsAndMarkdownNotesTheFilter()
    {
        var import = new AuditImport(
            Guid.NewGuid(), "audit.csv", AuditFileFormat.Csv, DateTimeOffset.UtcNow, "tester", null,
            new[] { Event("alice@contoso.com", "FileDownloaded", "2026-11-01T10:00:00Z", objectId: "report, final.xlsx") },
            AuditLogInsights.Analyze(new[] { Event("alice@contoso.com", "FileDownloaded", "2026-11-01T10:00:00Z") }));

        var csv = AuditInsightsWorkspace.ExportFilteredCsv(import, new AuditEventFilter(User: "alice"));
        var markdown = AuditInsightsWorkspace.ExportMarkdown(import, new AuditEventFilter(User: "alice"));

        Assert.Contains("\"report, final.xlsx\"", csv, StringComparison.Ordinal);
        Assert.Contains("Applied filter", markdown, StringComparison.Ordinal);
        Assert.Contains("user alice", markdown, StringComparison.Ordinal);
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class InMemoryStore : IAuditImportStore
    {
        private readonly Dictionary<Guid, AuditImport> _imports = new();

        public Task SaveAsync(AuditImport import, CancellationToken cancellationToken = default)
        {
            _imports[import.Id] = import;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditImportSummary>> ListImportsAsync(
            int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditImportSummary>>(
                _imports.Values.OrderByDescending(i => i.ImportedUtc).Take(take).Select(i => i.ToSummary()).ToList());

        public Task<AuditImport?> GetImportAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_imports.GetValueOrDefault(id));

        public Task DeleteImportAsync(Guid id, CancellationToken cancellationToken = default)
        {
            _imports.Remove(id);
            return Task.CompletedTask;
        }
    }
}
