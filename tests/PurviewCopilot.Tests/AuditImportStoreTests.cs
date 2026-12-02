using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Analytics;
using PurviewCopilot.Infrastructure.Data;
using Xunit;

namespace PurviewCopilot.Tests;

public class AuditImportStoreTests
{
    [WindowsFact]
    public async Task SqliteStore_RoundTripsAndDeletesEncryptedAuditImports()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-audit-store-" + Guid.NewGuid().ToString("N"));
        var store = new SqliteStore(directory);

        try
        {
            IAuditImportStore imports = store;

            var events = new[]
            {
                new AuditEvent(DateTimeOffset.Parse("2026-11-01T10:00:00Z"), "alice@contoso.com",
                    "FileDownloaded", "SharePoint", "203.0.113.5", "Browser", "report.xlsx"),
                new AuditEvent(DateTimeOffset.Parse("2026-11-01T23:30:00Z"), "bob@contoso.com",
                    "New-InboxRule", "Exchange", "198.51.100.9", "Outlook", "inbox")
            };
            var import = new AuditImport(
                Guid.NewGuid(), "audit.csv", AuditFileFormat.Csv, DateTimeOffset.UtcNow, "tester",
                new AuditColumnMapping("CreationDate", "UserIds", "Operations"), events,
                AuditLogInsights.Analyze(events));

            await imports.SaveAsync(import);

            var summary = Assert.Single(await imports.ListImportsAsync());
            Assert.Equal(2, summary.EventCount);
            Assert.Equal(import.Id, summary.Id);

            var loaded = await imports.GetImportAsync(import.Id);
            Assert.NotNull(loaded);
            Assert.Equal(2, loaded!.Events.Count);
            Assert.Equal("alice@contoso.com", loaded.Events[0].User);

            await imports.DeleteImportAsync(import.Id);
            Assert.Empty(await imports.ListImportsAsync());
            Assert.Null(await imports.GetImportAsync(import.Id));
        }
        finally
        {
            // The store opens private, unpooled connections, so disposing it releases the database
            // handle. ClearAllPools covers a connection opened elsewhere, and the retry absorbs an
            // antivirus or indexer handle that outlives the close on Windows.
            store.Dispose();
            DeleteWithRetry(directory);
        }
    }

    private static void DeleteWithRetry(string directory)
    {
        // Windows Defender and the search indexer can hold a freshly written database for seconds.
        const int attempts = 100;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }

                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < attempts)
            {
                Thread.Sleep(100);
            }
        }
    }
}
