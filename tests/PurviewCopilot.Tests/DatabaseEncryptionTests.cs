using System.Text;
using Microsoft.Data.Sqlite;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Security;
using Xunit;

namespace PurviewCopilot.Tests;

public class DatabaseEncryptionTests
{
    [Fact]
    public async Task DatabaseFile_IsEncrypted_AndReopensWithTheProtectedKey()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-cipher-" + Guid.NewGuid().ToString("N"));

        try
        {
            using (var store = new SqliteStore(directory, InMemorySecretProtector.Default))
            {
                await store.SaveAsync(Assessment("cipher-marker"));
                Assert.False(IsPlaintextDatabase(store.DatabasePath));
                Assert.DoesNotContain("cipher-marker", Encoding.UTF8.GetString(File.ReadAllBytes(store.DatabasePath)),
                    StringComparison.Ordinal);
                Assert.StartsWith(InMemorySecretProtector.Prefix,
                    File.ReadAllText(Path.Combine(directory, "purviewcopilot.key")), StringComparison.Ordinal);
            }

            using var reopened = new SqliteStore(directory, InMemorySecretProtector.Default);
            var loaded = await ((PurviewCopilot.Application.Abstractions.IAssessmentStore)reopened)
                .GetLatestAsync("tenant-cipher");

            Assert.NotNull(loaded);
            Assert.Equal("cipher-marker", Assert.Single(loaded!.Findings).Title);
        }
        finally
        {
            TempDirectory.Delete(directory);
        }
    }

    [Fact]
    public async Task PlaintextDatabase_IsMigratedBeforeTheStoreOpensIt()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-cipher-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "purviewcopilot.db");

        try
        {
            using (var plaintext = new SqliteConnection(
                $"Data Source={databasePath};Pooling=False"))
            {
                plaintext.Open();
                using var command = plaintext.CreateCommand();
                command.CommandText =
                    "CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);" +
                    "INSERT INTO settings(key, value) VALUES ('legacy','kept');";
                command.ExecuteNonQuery();
            }

            Assert.True(IsPlaintextDatabase(databasePath));

            using var store = new SqliteStore(directory, InMemorySecretProtector.Default);

            Assert.False(IsPlaintextDatabase(databasePath));
            using var encrypted = new SqliteConnection(
                $"Data Source={databasePath};Password={store.DatabaseKey};Pooling=False");
            encrypted.Open();
            using var read = encrypted.CreateCommand();
            read.CommandText = "SELECT value FROM settings WHERE key='legacy'";
            Assert.Equal("kept", read.ExecuteScalar());
        }
        finally
        {
            TempDirectory.Delete(directory);
        }
    }

    [Fact]
    public async Task Database_CannotBeOpenedWithTheWrongKey()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-cipher-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var store = new SqliteStore(directory, InMemorySecretProtector.Default);
            await store.SaveAsync(Assessment("cipher-marker"));

            using var wrong = new SqliteConnection(
                $"Data Source={store.DatabasePath};Password={Convert.ToBase64String(new byte[32])};Pooling=False");

            Assert.Throws<SqliteException>(() => wrong.Open());
        }
        finally
        {
            TempDirectory.Delete(directory);
        }
    }

    private static bool IsPlaintextDatabase(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[16];
        return stream.Read(header) == header.Length && header.SequenceEqual("SQLite format 3\0"u8);
    }

    private static PurviewCopilot.Domain.AssessmentResult Assessment(string marker)
    {
        var finding = new PurviewCopilot.Domain.Finding(
            "DLP-01", PurviewCopilot.Domain.ModuleKey.DataLossPrevention, marker,
            PurviewCopilot.Domain.FindingStatus.Fail, PurviewCopilot.Domain.Severity.High,
            "evidence", "remediation", Array.Empty<string>());

        return new PurviewCopilot.Domain.AssessmentResult(
            Guid.NewGuid(), "tenant-cipher", DateTimeOffset.UtcNow, "AssessmentOnly",
            new PurviewCopilot.Domain.ScoreSet(70, 70, 70, 70, PurviewCopilot.Domain.MaturityLevel.Defined,
                0, 70, 70, 70, Array.Empty<PurviewCopilot.Domain.ModuleScore>()),
            new[] { finding }, Array.Empty<PurviewCopilot.Domain.Recommendation>(), 49);
    }
}
