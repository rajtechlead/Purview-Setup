using Microsoft.Data.Sqlite;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Security;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// SEC-14 through the <see cref="ISecretProtector"/> seam: the deterministic protector and the
/// store's encryption path run on any host. One supplemental Windows test still exercises real
/// DPAPI, which needs a Windows user profile.
/// </summary>
public class SecretProtectorTests
{
    private static AssessmentResult Assessment(string marker) =>
        new(
            Guid.NewGuid(), "tenant-secret", DateTimeOffset.UtcNow, "AssessmentOnly",
            new ScoreSet(70, 70, 70, 70, MaturityLevel.Defined, 0, 70, 70, 70, Array.Empty<ModuleScore>()),
            new[]
            {
                new Finding("DLP-01", ModuleKey.DataLossPrevention, marker, FindingStatus.Fail, Severity.High,
                    "evidence", "remediation", Array.Empty<string>())
            },
            Array.Empty<Recommendation>(), 49);

    [Fact]
    public void InMemoryProtector_RoundTripsAndIsDeterministic()
    {
        var protector = InMemorySecretProtector.Default;

        var first = protector.Protect("lab-secret");
        var second = protector.Protect("lab-secret");

        Assert.StartsWith(InMemorySecretProtector.Prefix, first, StringComparison.Ordinal);
        Assert.Equal(first, second);
        Assert.True(protector.IsProtected(first));
        Assert.Equal("lab-secret", protector.Unprotect(first));
    }

    [Fact]
    public void InMemoryProtector_RejectsTamperedOrMalformedCiphertext()
    {
        var protector = InMemorySecretProtector.Default;
        var payload = protector.Protect("lab-secret");
        var bytes = Convert.FromBase64String(payload[InMemorySecretProtector.Prefix.Length..]);
        bytes[^1] ^= 0xFF;

        Assert.Null(protector.Unprotect(InMemorySecretProtector.Prefix + Convert.ToBase64String(bytes)));
        Assert.Null(protector.Unprotect(InMemorySecretProtector.Prefix + "not-base64"));
        Assert.Null(protector.Unprotect(InMemorySecretProtector.Prefix));
    }

    [Fact]
    public void Protectors_PassThroughValuesThatWereNeverProtected()
    {
        Assert.Equal("plain", InMemorySecretProtector.Default.Unprotect("plain"));
        Assert.False(InMemorySecretProtector.Default.IsProtected("plain"));
        Assert.Equal(string.Empty, InMemorySecretProtector.Default.Protect(string.Empty));
    }

    [Fact]
    public async Task SqliteStore_EncryptsWithTheInjectedProtector_AndRestoresIt()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-protector-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var store = new SqliteStore(directory, InMemorySecretProtector.Default);
            const string marker = "Contoso-Secret-Evidence-Marker";

            await store.SaveAsync(Assessment(marker));

            using var connection = new SqliteConnection($"Data Source={store.DatabasePath};Password={store.DatabaseKey};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT payload FROM assessments WHERE tenant_id='tenant-secret'";
            var raw = (string)command.ExecuteScalar()!;

            Assert.DoesNotContain(marker, raw, StringComparison.Ordinal);
            Assert.StartsWith(InMemorySecretProtector.Prefix, raw, StringComparison.Ordinal);

            var loaded = await ((IAssessmentStore)store).GetLatestAsync("tenant-secret");

            Assert.NotNull(loaded);
            Assert.Equal(marker, Assert.Single(loaded!.Findings).Title);
        }
        finally
        {
            TempDirectory.Delete(directory);
        }
    }

    [Fact]
    public async Task SqliteStore_WithATamperedPayload_ReturnsNoEvidence()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-protector-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var store = new SqliteStore(directory, InMemorySecretProtector.Default);
            await store.SaveAsync(Assessment("tamper-target"));

            using (var connection = new SqliteConnection($"Data Source={store.DatabasePath};Password={store.DatabaseKey};Pooling=False"))
            {
                connection.Open();
                using var update = connection.CreateCommand();
                update.CommandText = "UPDATE assessments SET payload='test:v1:AAAA' WHERE tenant_id='tenant-secret'";
                update.ExecuteNonQuery();
            }

            Assert.Null(await ((IAssessmentStore)store).GetLatestAsync("tenant-secret"));
        }
        finally
        {
            TempDirectory.Delete(directory);
        }
    }

    /// <summary>Supplemental smoke test: the real Windows protector, not the test fixture.</summary>
    [WindowsFact]
    public void DpapiProtector_RoundTripsAndRejectsTampering()
    {
        var protector = DpapiSecretProtector.Default;
        var payload = protector.Protect("real-dpapi-secret");

        Assert.StartsWith(DpapiSecretProtector.Prefix, payload, StringComparison.Ordinal);
        Assert.Equal("real-dpapi-secret", protector.Unprotect(payload));

        var bytes = Convert.FromBase64String(payload[DpapiSecretProtector.Prefix.Length..]);
        bytes[0] ^= 0xFF;
        Assert.Null(protector.Unprotect(DpapiSecretProtector.Prefix + Convert.ToBase64String(bytes)));
    }
}
