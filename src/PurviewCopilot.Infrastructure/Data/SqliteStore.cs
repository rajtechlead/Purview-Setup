using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Analytics;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Security;

namespace PurviewCopilot.Infrastructure.Data;

/// <summary>
/// Single SQLite store implementing every persistence port. Local-only by design: no telemetry,
/// no cloud dependency. Optional SQL Server can be added by implementing the same ports.
/// </summary>
public sealed class SqliteStore :
    IAssessmentStore,
    IChangePlanStore,
    IApprovalStore,
    IBackupStore,
    IAuditLog,
    IAiUsageStore,
    IFindingActionStore,
    ISettingsStore,
    ITenantProfileStore,
    IAuditImportStore,
    IApproverStore,
    IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static ReadOnlySpan<byte> PlaintextHeader => "SQLite format 3\0"u8;
    private readonly string _connectionString;
    private readonly string _databaseKey;
    private readonly object _auditGate = new();
    private readonly ISecretProtector _protector;
    private bool _disposed;

    /// <param name="protector">
    /// Defaults to Windows DPAPI, the production protector. Tests and offline demos pass
    /// <see cref="PurviewCopilot.Infrastructure.Security.InMemorySecretProtector"/> so the
    /// encryption path runs without a Windows profile.
    /// </param>
    public SqliteStore(string dataDirectory, ISecretProtector? protector = null)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
            throw new ArgumentException("A data directory is required.", nameof(dataDirectory));

        _protector = protector ?? PurviewCopilot.Infrastructure.Security.SecretProtection.Default;

        Directory.CreateDirectory(dataDirectory);
        var databasePath = Path.Combine(dataDirectory, "purviewcopilot.db");
        _databaseKey = LoadOrCreateKey(Path.Combine(dataDirectory, "purviewcopilot.key"));
        EncryptExistingDatabase(databasePath, _databaseKey);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Password = _databaseKey,
            // Windows keeps a pooled or shared-cache connection's file handle open after the using
            // scope ends, so deleting or moving the database fails with "being used by another
            // process". Connections here are short-lived, and WAL already serialises readers and
            // the writer, so open private, unpooled connections that close deterministically.
            Cache = SqliteCacheMode.Private,
            Pooling = false
        }.ToString();

        Initialize();
    }

    public string DatabasePath => new SqliteConnectionStringBuilder(_connectionString).DataSource;

    /// <summary>Test seam: direct connections must supply the same database key.</summary>
    internal string DatabaseKey => _databaseKey;

    /// <summary>
    /// The database key is random per data directory and protected by the same secret protector as
    /// the payloads. A copied database without the key file (or another Windows profile's DPAPI
    /// key) cannot be opened.
    /// </summary>
    private string LoadOrCreateKey(string keyPath)
    {
        if (!File.Exists(keyPath))
        {
            var created = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            // Write beside the key and move it into place, so a crash mid-write cannot leave a
            // half-written key file that would make the database unreadable.
            var pending = keyPath + ".tmp";
            File.WriteAllText(pending, _protector.Protect(created));
            File.Move(pending, keyPath, overwrite: true);
            return created;
        }

        var stored = File.ReadAllText(keyPath).Trim();
        if (!_protector.IsProtected(stored))
        {
            throw new InvalidOperationException(
                $"The database key file {keyPath} is not protected; refusing to open the database.");
        }

        var key = _protector.Unprotect(stored);
        return string.IsNullOrWhiteSpace(key)
            ? throw new InvalidOperationException(
                $"The database key file {keyPath} cannot be unprotected for this Windows profile.")
            : key;
    }

    /// <summary>
    /// One-time upgrade for databases written before page encryption: copy the schema and rows into
    /// a new encrypted file, then replace the original. The copy runs inside SQLite, so types and
    /// values are preserved without re-serialising them. The plaintext backup exists only until the
    /// replace succeeds.
    /// </summary>
    private static void EncryptExistingDatabase(string databasePath, string key)
    {
        if (!File.Exists(databasePath) || !IsPlaintextDatabase(databasePath)) return;

        var encryptedPath = databasePath + ".encrypting";
        var backupPath = databasePath + ".plaintext-backup";
        try
        {
            if (File.Exists(encryptedPath)) File.Delete(encryptedPath);
            if (File.Exists(backupPath)) File.Delete(backupPath);

            var destination = new SqliteConnectionStringBuilder
            {
                DataSource = encryptedPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Password = key,
                Cache = SqliteCacheMode.Private,
                Pooling = false
            }.ToString();

            using (var connection = new SqliteConnection(destination))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText =
                    "ATTACH DATABASE $path AS source KEY '';" +
                    "PRAGMA foreign_keys=OFF;";
                command.Parameters.AddWithValue("$path", databasePath);
                command.ExecuteNonQuery();
                command.Parameters.Clear();

                var objects = new List<(string Type, string Name, string Sql)>();
                command.CommandText =
                    "SELECT type, name, sql FROM source.sqlite_master " +
                    "WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite_%' ORDER BY rowid";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        objects.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
                    }
                }

                using var transaction = connection.BeginTransaction();
                command.Transaction = transaction;

                foreach (var item in objects.Where(item => item.Type == "table"))
                {
                    command.CommandText = item.Sql;
                    command.ExecuteNonQuery();
                }

                foreach (var table in objects.Where(item => item.Type == "table"))
                {
                    // Table names come from sqlite_master and are quoted as identifiers; SQLite
                    // cannot bind an identifier, so this concatenation is the safe form.
                    command.CommandText = "INSERT INTO main." + Quote(table.Name) + " SELECT * FROM source." + Quote(table.Name); // NOSONAR
                    command.ExecuteNonQuery();
                }

                foreach (var item in objects.Where(item => item.Type != "table"))
                {
                    command.CommandText = item.Sql;
                    command.ExecuteNonQuery();
                }

                transaction.Commit();
                command.Transaction = null;
                command.CommandText = "DETACH DATABASE source;";
                command.ExecuteNonQuery();
            }

            foreach (var suffix in new[] { "-wal", "-shm" })
            {
                var sidecar = databasePath + suffix;
                if (File.Exists(sidecar)) File.Delete(sidecar);
            }

            File.Replace(encryptedPath, databasePath, backupPath);
            File.Delete(backupPath);
        }
        finally
        {
            if (File.Exists(encryptedPath)) File.Delete(encryptedPath);
            if (File.Exists(backupPath)) File.Delete(backupPath);
        }
    }

    private static string Quote(string identifier) =>
        "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static bool IsPlaintextDatabase(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[16];
        return stream.Read(header) == header.Length && header.SequenceEqual(PlaintextHeader);
    }

    /// <summary>
    /// Ends this store's lifetime. Every connection is private and unpooled, so disposing closes
    /// its file handle without clearing SQLite's process-wide pools for other connections.
    /// </summary>
    public void Dispose() => _disposed = true;

    private void Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            PRAGMA journal_mode=WAL;
            PRAGMA foreign_keys=ON;

            CREATE TABLE IF NOT EXISTS assessments (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                run_utc TEXT NOT NULL,
                mode TEXT NOT NULL,
                overall REAL NOT NULL,
                payload TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_assessments_tenant ON assessments(tenant_id, run_utc DESC);

            CREATE TABLE IF NOT EXISTS change_plans (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                created_utc TEXT NOT NULL,
                state TEXT NOT NULL,
                payload TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_plans_tenant ON change_plans(tenant_id, created_utc DESC);

            CREATE TABLE IF NOT EXISTS approvals (
                id TEXT PRIMARY KEY,
                plan_id TEXT NOT NULL UNIQUE,
                state TEXT NOT NULL,
                updated_utc TEXT NOT NULL,
                payload TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS backups (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                created_utc TEXT NOT NULL,
                label TEXT NOT NULL,
                payload TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_backups_tenant ON backups(tenant_id, created_utc DESC);

            CREATE TABLE IF NOT EXISTS audit_log (
                id TEXT PRIMARY KEY,
                at_utc TEXT NOT NULL,
                actor TEXT NOT NULL,
                action TEXT NOT NULL,
                target TEXT NOT NULL,
                detail TEXT NOT NULL,
                correlation_id TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_audit_at ON audit_log(at_utc DESC);

            CREATE TABLE IF NOT EXISTS ai_usage (
                id TEXT PRIMARY KEY,
                provider_id TEXT NOT NULL,
                model TEXT NOT NULL,
                prompt_tokens INTEGER NOT NULL,
                completion_tokens INTEGER NOT NULL,
                cost REAL NOT NULL,
                succeeded INTEGER NOT NULL,
                error_code TEXT NULL,
                at_utc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_ai_usage_at ON ai_usage(at_utc DESC);

            CREATE TABLE IF NOT EXISTS settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS tenant_profiles (
                tenant_id TEXT PRIMARY KEY,
                display_name TEXT NOT NULL,
                updated_utc TEXT NOT NULL,
                payload TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS finding_actions (
                finding_id TEXT NOT NULL,
                tenant_id TEXT NOT NULL,
                owner TEXT NOT NULL,
                due_utc TEXT NULL,
                status TEXT NOT NULL,
                notes TEXT NOT NULL,
                updated_utc TEXT NOT NULL,
                PRIMARY KEY (finding_id, tenant_id)
            );

            CREATE TABLE IF NOT EXISTS baselines (
                tenant_id TEXT PRIMARY KEY,
                updated_utc TEXT NOT NULL,
                payload TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS approver_invitations (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                upn TEXT NOT NULL,
                status TEXT NOT NULL,
                invited_utc TEXT NOT NULL,
                payload TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_approver_invitations_tenant ON approver_invitations(tenant_id, invited_utc DESC);

            CREATE TABLE IF NOT EXISTS approver_decisions (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                invitation_id TEXT NOT NULL,
                plan_id TEXT NOT NULL,
                decided_utc TEXT NOT NULL,
                payload TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_approver_decisions_tenant ON approver_decisions(tenant_id, decided_utc DESC);
            -- One decision per approver per plan, whatever channel delivered it.
            CREATE UNIQUE INDEX IF NOT EXISTS ux_approver_decision ON approver_decisions(invitation_id, plan_id);

            CREATE TABLE IF NOT EXISTS audit_imports (
                id TEXT PRIMARY KEY,
                source_file TEXT NOT NULL,
                format TEXT NOT NULL,
                imported_utc TEXT NOT NULL,
                imported_by TEXT NOT NULL,
                event_count INTEGER NOT NULL,
                finding_count INTEGER NOT NULL,
                first_event TEXT NULL,
                last_event TEXT NULL,
                mapping_summary TEXT NOT NULL,
                payload TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_audit_imports_at ON audit_imports(imported_utc DESC);
            """;
        command.ExecuteNonQuery();

        EnsureAuditChain();
    }

    private void EnsureAuditChain()
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var connection = Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(audit_log)";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                columns.Add(reader.GetString(1));
            }
        }

        if (!columns.Contains("prev_hash"))
        {
            Execute("ALTER TABLE audit_log ADD COLUMN prev_hash TEXT NULL");
        }

        if (!columns.Contains("entry_hash"))
        {
            Execute("ALTER TABLE audit_log ADD COLUMN entry_hash TEXT NULL");
        }

        if (int.TryParse(Scalar("SELECT COUNT(*) FROM audit_log WHERE entry_hash IS NULL"), out var missing) && missing > 0)
        {
            BackfillAuditChain();
        }
    }

    /// <summary>
    /// Databases created before the chain existed are hashed in insertion order so the chain is
    /// valid from the upgrade point forward. It cannot attest to edits made before that point.
    /// </summary>
    private void BackfillAuditChain()
    {
        var rows = new List<(long RowId, string Id, string At, string Actor, string Action, string Target, string Detail, string? Correlation)>();

        using (var connection = Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT rowid, id, at_utc, actor, action, target, detail, correlation_id FROM audit_log ORDER BY rowid ASC";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                rows.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7)));
            }
        }

        var previous = string.Empty;
        using var writeConnection = Open();
        using var transaction = writeConnection.BeginTransaction();

        foreach (var row in rows)
        {
            var hash = AuditHash(row.Id, row.At, row.Actor, row.Action, row.Target, row.Detail, row.Correlation, previous);
            using var command = writeConnection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE audit_log SET prev_hash=$prev, entry_hash=$hash WHERE rowid=$rowid";
            command.Parameters.AddWithValue("$prev", previous);
            command.Parameters.AddWithValue("$hash", hash);
            command.Parameters.AddWithValue("$rowid", row.RowId);
            command.ExecuteNonQuery();
            previous = hash;
        }

        transaction.Commit();
    }

    private SqliteConnection Open()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    // ---------------- Assessments ----------------

    public Task SaveAsync(AssessmentResult result, CancellationToken cancellationToken = default)
    {
        Execute(
            "INSERT OR REPLACE INTO assessments(id, tenant_id, run_utc, mode, overall, payload) VALUES ($id,$tenant,$run,$mode,$overall,$payload)",
            ("$id", result.Id.ToString()),
            ("$tenant", result.TenantId),
            ("$run", Iso(result.RunUtc)),
            ("$mode", result.Mode),
            ("$overall", result.Scores.Overall),
            ("$payload", ProtectPayload(JsonSerializer.Serialize(result, Json))));

        return Task.CompletedTask;
    }

    private Task<AssessmentResult?> GetLatestAssessmentAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        var payload = UnprotectPayload(Scalar(
            "SELECT payload FROM assessments WHERE tenant_id=$tenant ORDER BY run_utc DESC LIMIT 1",
            ("$tenant", tenantId)));

        return Task.FromResult(Deserialize<AssessmentResult>(payload));
    }

    private Task<IReadOnlyList<AssessmentResult>> ListAssessmentsAsync(string tenantId, int take = 50, CancellationToken cancellationToken = default)
    {
        var results = new List<AssessmentResult>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload FROM assessments WHERE tenant_id=$tenant ORDER BY run_utc DESC LIMIT $take";
        command.Parameters.AddWithValue("$tenant", tenantId);
        command.Parameters.AddWithValue("$take", take);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var item = Deserialize<AssessmentResult>(UnprotectPayload(reader.GetString(0)));
            if (item is not null) results.Add(item);
        }

        return Task.FromResult<IReadOnlyList<AssessmentResult>>(results);
    }

    // ---------------- Change plans ----------------

    public Task SaveAsync(ChangePlan plan, CancellationToken cancellationToken = default)
    {
        Execute(
            "INSERT OR REPLACE INTO change_plans(id, tenant_id, created_utc, state, payload) VALUES ($id,$tenant,$created,$state,$payload)",
            ("$id", plan.Id.ToString()),
            ("$tenant", plan.TenantId),
            ("$created", Iso(plan.CreatedUtc)),
            ("$state", "Planned"),
            ("$payload", ProtectPayload(JsonSerializer.Serialize(plan, Json))));

        return Task.CompletedTask;
    }

    public Task<ChangePlan?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Deserialize<ChangePlan>(UnprotectPayload(
            Scalar("SELECT payload FROM change_plans WHERE id=$id", ("$id", id.ToString())))));

    private Task<IReadOnlyList<ChangePlan>> ListPlansAsync(string tenantId, int take = 50, CancellationToken cancellationToken = default)
    {
        var plans = new List<ChangePlan>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload FROM change_plans WHERE tenant_id=$tenant ORDER BY created_utc DESC LIMIT $take";
        command.Parameters.AddWithValue("$tenant", tenantId);
        command.Parameters.AddWithValue("$take", take);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var plan = Deserialize<ChangePlan>(UnprotectPayload(reader.GetString(0)));
            if (plan is not null) plans.Add(plan);
        }

        return Task.FromResult<IReadOnlyList<ChangePlan>>(plans);
    }

    public Task UpdateStateAsync(Guid planId, string state, CancellationToken cancellationToken = default)
    {
        Execute("UPDATE change_plans SET state=$state WHERE id=$id", ("$state", state), ("$id", planId.ToString()));
        return Task.CompletedTask;
    }

    // ---------------- Approvals ----------------

    public Task SaveAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
    {
        Execute(
            "INSERT OR REPLACE INTO approvals(id, plan_id, state, updated_utc, payload) VALUES ($id,$plan,$state,$updated,$payload)",
            ("$id", request.Id.ToString()),
            ("$plan", request.PlanId.ToString()),
            ("$state", request.State.ToString()),
            ("$updated", Iso(request.UpdatedUtc)),
            ("$payload", ProtectPayload(JsonSerializer.Serialize(request, Json))));

        return Task.CompletedTask;
    }

    public Task<ApprovalRequest?> GetByPlanAsync(Guid planId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Deserialize<ApprovalRequest>(UnprotectPayload(Scalar(
            "SELECT payload FROM approvals WHERE plan_id=$plan", ("$plan", planId.ToString())))));

    // ---------------- Backups ----------------

    public Task SaveAsync(ConfigurationBackup backup, CancellationToken cancellationToken = default)
    {
        Execute(
            "INSERT OR REPLACE INTO backups(id, tenant_id, created_utc, label, payload) VALUES ($id,$tenant,$created,$label,$payload)",
            ("$id", backup.Id.ToString()),
            ("$tenant", backup.TenantId),
            ("$created", Iso(backup.CreatedUtc)),
            ("$label", backup.Label),
            ("$payload", ProtectPayload(JsonSerializer.Serialize(backup, Json))));

        return Task.CompletedTask;
    }

    private Task<ConfigurationBackup?> GetLatestBackupAsync(string tenantId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Deserialize<ConfigurationBackup>(UnprotectPayload(Scalar(
            "SELECT payload FROM backups WHERE tenant_id=$tenant ORDER BY created_utc DESC LIMIT 1",
            ("$tenant", tenantId)))));

    private Task<IReadOnlyList<ConfigurationBackup>> ListBackupsAsync(string tenantId, int take = 20, CancellationToken cancellationToken = default)
    {
        var items = new List<ConfigurationBackup>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload FROM backups WHERE tenant_id=$tenant ORDER BY created_utc DESC LIMIT $take";
        command.Parameters.AddWithValue("$tenant", tenantId);
        command.Parameters.AddWithValue("$take", take);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var item = Deserialize<ConfigurationBackup>(UnprotectPayload(reader.GetString(0)));
            if (item is not null) items.Add(item);
        }

        return Task.FromResult<IReadOnlyList<ConfigurationBackup>>(items);
    }

    // ---------------- Audit ----------------

    public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        lock (_auditGate)
        {
            var previous = Scalar("SELECT entry_hash FROM audit_log ORDER BY rowid DESC LIMIT 1") ?? string.Empty;
            var hash = AuditHash(entry.Id.ToString(), Iso(entry.AtUtc), entry.Actor, entry.Action,
                entry.Target, entry.Detail, entry.CorrelationId, previous);

            Execute(
                "INSERT INTO audit_log(id, at_utc, actor, action, target, detail, correlation_id, prev_hash, entry_hash) VALUES ($id,$at,$actor,$action,$target,$detail,$corr,$prev,$hash)",
                ("$id", entry.Id.ToString()),
                ("$at", Iso(entry.AtUtc)),
                ("$actor", entry.Actor),
                ("$action", entry.Action),
                ("$target", entry.Target),
                ("$detail", entry.Detail),
                ("$corr", entry.CorrelationId),
                ("$prev", previous),
                ("$hash", hash));
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditEntry>> ReadAsync(int take = 200, CancellationToken cancellationToken = default)
    {
        var entries = new List<AuditEntry>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, at_utc, actor, action, target, detail, correlation_id FROM audit_log ORDER BY at_utc DESC LIMIT $take";
        command.Parameters.AddWithValue("$take", take);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            entries.Add(new AuditEntry(
                Guid.Parse(reader.GetString(0)),
                DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return Task.FromResult<IReadOnlyList<AuditEntry>>(entries);
    }

    /// <summary>
    /// Recomputes the SHA-256 chain in insertion order. An edited row breaks the chain at that
    /// entry; a deleted row breaks it at the next one. This is tamper evidence, not prevention.
    /// </summary>
    public Task<AuditChainStatus> VerifyAsync(CancellationToken cancellationToken = default)
    {
        var previous = string.Empty;
        var verified = 0;

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, at_utc, actor, action, target, detail, correlation_id, prev_hash, entry_hash FROM audit_log ORDER BY rowid ASC";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var id = reader.GetString(0);
            var storedPrevious = reader.IsDBNull(7) ? string.Empty : reader.GetString(7);
            var storedHash = reader.IsDBNull(8) ? string.Empty : reader.GetString(8);

            if (storedHash.Length == 0)
            {
                return Task.FromResult(new AuditChainStatus(false, verified, id,
                    $"Entry {id} has no hash; the audit chain cannot be verified."));
            }

            var expected = AuditHash(id, reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), previous);

            if (!string.Equals(storedPrevious, previous, StringComparison.Ordinal) ||
                !string.Equals(storedHash, expected, StringComparison.Ordinal))
            {
                return Task.FromResult(new AuditChainStatus(false, verified, id,
                    $"Audit chain broken at entry {id}; the row or its predecessor was modified."));
            }

            previous = storedHash;
            verified++;
        }

        return Task.FromResult(new AuditChainStatus(true, verified, null,
            verified == 0 ? "Audit log is empty." : $"Audit chain valid across {verified} entr{(verified == 1 ? "y" : "ies")}."));
    }

    private static string AuditHash(string id, string at, string actor, string action, string target, string detail, string? correlation, string previous)
    {
        var canonical = string.Join('\u001f', id, at, actor, action, target, detail, correlation ?? string.Empty, previous);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    // ---------------- Finding actions ----------------

    public Task SaveAsync(FindingAction action, CancellationToken cancellationToken = default)
    {
        Execute(
            """
            INSERT INTO finding_actions(finding_id, tenant_id, owner, due_utc, status, notes, updated_utc)
            VALUES ($id,$tenant,$owner,$due,$status,$notes,$updated)
            ON CONFLICT(finding_id, tenant_id) DO UPDATE SET
                owner=$owner, due_utc=$due, status=$status, notes=$notes, updated_utc=$updated
            """,
            ("$id", action.FindingId),
            ("$tenant", action.TenantId),
            ("$owner", action.Owner),
            ("$due", action.DueUtc is null ? null : Iso(action.DueUtc.Value)),
            ("$status", action.Status.ToString()),
            ("$notes", string.IsNullOrEmpty(action.Notes) ? string.Empty : _protector.Protect(action.Notes)),
            ("$updated", Iso(action.UpdatedUtc)));

        return Task.CompletedTask;
    }

    private Task<IReadOnlyList<FindingAction>> ListFindingActionsAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        var actions = new List<FindingAction>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT finding_id, tenant_id, owner, due_utc, status, notes, updated_utc FROM finding_actions WHERE tenant_id=$tenant ORDER BY updated_utc DESC, finding_id";
        command.Parameters.AddWithValue("$tenant", tenantId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            actions.Add(new FindingAction(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                Enum.TryParse<ActionStatus>(reader.GetString(4), out var status) ? status : ActionStatus.Open,
                _protector.Unprotect(reader.GetString(5)) ?? string.Empty,
                DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)));
        }

        return Task.FromResult<IReadOnlyList<FindingAction>>(actions);
    }

    Task<IReadOnlyList<FindingAction>> IFindingActionStore.ListAsync(string tenantId, CancellationToken cancellationToken) =>
        ListFindingActionsAsync(tenantId, cancellationToken);

    // ---------------- Approver invitations and decisions ----------------

    public Task SaveInvitationAsync(ApproverInvitation invitation, CancellationToken cancellationToken = default)
    {
        Execute(
            """
            INSERT INTO approver_invitations(id, tenant_id, upn, status, invited_utc, payload)
            VALUES ($id,$tenant,$upn,$status,$invited,$payload)
            ON CONFLICT(id) DO UPDATE SET
                status=$status, payload=$payload
            """,
            ("$id", invitation.Id.ToString()),
            ("$tenant", invitation.TenantId),
            ("$upn", invitation.Upn),
            ("$status", invitation.Status.ToString()),
            ("$invited", Iso(invitation.InvitedUtc)),
            ("$payload", JsonSerializer.Serialize(invitation, Json)));

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ApproverInvitation>> ListInvitationsAsync(
        string tenantId,
        CancellationToken cancellationToken = default)
    {
        var invitations = new List<ApproverInvitation>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT payload FROM approver_invitations WHERE tenant_id=$tenant ORDER BY invited_utc DESC";
        command.Parameters.AddWithValue("$tenant", tenantId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (JsonSerializer.Deserialize<ApproverInvitation>(reader.GetString(0), Json) is { } invitation)
            {
                invitations.Add(invitation);
            }
        }

        return Task.FromResult<IReadOnlyList<ApproverInvitation>>(invitations);
    }

    public Task SaveDecisionAsync(ApproverDecisionRecord decision, CancellationToken cancellationToken = default)
    {
        Execute(
            """
            INSERT INTO approver_decisions(id, tenant_id, invitation_id, plan_id, decided_utc, payload)
            VALUES ($id,$tenant,$invitation,$plan,$decided,$payload)
            """,
            ("$id", decision.Id.ToString()),
            ("$tenant", decision.TenantId),
            ("$invitation", decision.InvitationId.ToString()),
            ("$plan", decision.PlanId.ToString()),
            ("$decided", Iso(decision.DecidedUtc)),
            ("$payload", JsonSerializer.Serialize(decision, Json)));

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ApproverDecisionRecord>> ListDecisionsAsync(
        string tenantId,
        CancellationToken cancellationToken = default)
    {
        var decisions = new List<ApproverDecisionRecord>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT payload FROM approver_decisions WHERE tenant_id=$tenant ORDER BY decided_utc DESC";
        command.Parameters.AddWithValue("$tenant", tenantId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (JsonSerializer.Deserialize<ApproverDecisionRecord>(reader.GetString(0), Json) is { } decision)
            {
                decisions.Add(decision);
            }
        }

        return Task.FromResult<IReadOnlyList<ApproverDecisionRecord>>(decisions);
    }

    // ---------------- AI usage ----------------

    public Task RecordAsync(AiUsageRecord record, CancellationToken cancellationToken = default)
    {
        Execute(
            "INSERT INTO ai_usage(id, provider_id, model, prompt_tokens, completion_tokens, cost, succeeded, error_code, at_utc) VALUES ($id,$provider,$model,$prompt,$completion,$cost,$ok,$error,$at)",
            ("$id", record.Id.ToString()),
            ("$provider", record.ProviderId),
            ("$model", record.Model),
            ("$prompt", record.PromptTokens),
            ("$completion", record.CompletionTokens),
            ("$cost", record.EstimatedCostUsd),
            ("$ok", record.Succeeded ? 1 : 0),
            ("$error", record.ErrorCode),
            ("$at", Iso(record.AtUtc)));

        return Task.CompletedTask;
    }

    private Task<IReadOnlyList<AiUsageRecord>> ListUsageAsync(string? providerId = null, int take = 500, CancellationToken cancellationToken = default)
    {
        var records = new List<AiUsageRecord>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = providerId is null
            ? "SELECT id, provider_id, model, prompt_tokens, completion_tokens, cost, succeeded, error_code, at_utc FROM ai_usage ORDER BY at_utc DESC LIMIT $take"
            : "SELECT id, provider_id, model, prompt_tokens, completion_tokens, cost, succeeded, error_code, at_utc FROM ai_usage WHERE provider_id=$provider ORDER BY at_utc DESC LIMIT $take";

        command.Parameters.AddWithValue("$take", take);
        if (providerId is not null) command.Parameters.AddWithValue("$provider", providerId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            records.Add(new AiUsageRecord(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetInt32(3),
                reader.GetInt32(4),
                reader.GetDouble(5),
                reader.GetInt32(6) == 1,
                reader.IsDBNull(7) ? null : reader.GetString(7),
                DateTimeOffset.Parse(reader.GetString(8), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)));
        }

        return Task.FromResult<IReadOnlyList<AiUsageRecord>>(records);
    }

    private Task<AiUsageTotals> GetUsageTotalsAsync(CancellationToken cancellationToken = default)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*),
                   COALESCE(SUM(CASE WHEN succeeded = 0 THEN 1 ELSE 0 END), 0),
                   COALESCE(SUM(prompt_tokens), 0),
                   COALESCE(SUM(completion_tokens), 0),
                   COALESCE(SUM(cost), 0),
                   COUNT(DISTINCT provider_id)
            FROM ai_usage
            """;

        using var reader = command.ExecuteReader();
        reader.Read();

        return Task.FromResult(new AiUsageTotals(
            checked((int)reader.GetInt64(0)),
            checked((int)reader.GetInt64(1)),
            checked((int)reader.GetInt64(2)),
            checked((int)reader.GetInt64(3)),
            reader.GetDouble(4),
            checked((int)reader.GetInt64(5))));
    }

    // ---------------- Offline audit imports ----------------

    public Task SaveAsync(AuditImport import, CancellationToken cancellationToken = default)
    {
        var summary = import.ToSummary();
        Execute(
            """
            INSERT OR REPLACE INTO audit_imports
                (id, source_file, format, imported_utc, imported_by, event_count, finding_count,
                 first_event, last_event, mapping_summary, payload)
            VALUES ($id,$source,$format,$imported,$by,$events,$findings,$first,$last,$mapping,$payload)
            """,
            ("$id", import.Id.ToString()),
            ("$source", summary.SourceFile),
            ("$format", summary.Format.ToString()),
            ("$imported", Iso(summary.ImportedUtc)),
            ("$by", summary.ImportedBy),
            ("$events", summary.EventCount),
            ("$findings", summary.FindingCount),
            ("$first", summary.FirstEvent is null ? null : Iso(summary.FirstEvent.Value)),
            ("$last", summary.LastEvent is null ? null : Iso(summary.LastEvent.Value)),
            ("$mapping", summary.MappingSummary),
            ("$payload", ProtectPayload(JsonSerializer.Serialize(import, Json))));

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditImportSummary>> ListImportsAsync(
        int take = 50,
        CancellationToken cancellationToken = default)
    {
        var imports = new List<AuditImportSummary>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, source_file, format, imported_utc, imported_by, event_count,
                   finding_count, first_event, last_event, mapping_summary
            FROM audit_imports ORDER BY imported_utc DESC LIMIT $take
            """;
        command.Parameters.AddWithValue("$take", Math.Max(1, take));

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            imports.Add(new AuditImportSummary(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                Enum.TryParse<AuditFileFormat>(reader.GetString(2), out var format) ? format : AuditFileFormat.Csv,
                DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
                reader.GetString(4),
                checked((int)reader.GetInt64(5)),
                checked((int)reader.GetInt64(6)),
                reader.IsDBNull(7) ? null : DateTimeOffset.Parse(reader.GetString(7), CultureInfo.InvariantCulture),
                reader.IsDBNull(8) ? null : DateTimeOffset.Parse(reader.GetString(8), CultureInfo.InvariantCulture),
                reader.GetString(9)));
        }

        return Task.FromResult<IReadOnlyList<AuditImportSummary>>(imports);
    }

    public Task<AuditImport?> GetImportAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Deserialize<AuditImport>(UnprotectPayload(Scalar(
            "SELECT payload FROM audit_imports WHERE id=$id", ("$id", id.ToString())))));

    public Task DeleteImportAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Execute("DELETE FROM audit_imports WHERE id=$id", ("$id", id.ToString()));
        return Task.CompletedTask;
    }

    // ---------------- Settings ----------------

    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        var payload = Scalar("SELECT value FROM settings WHERE key='app'");
        var settings = Deserialize<AppSettings>(payload) ?? AppSettings.CreateDefault();

        if (settings.Providers.Count == 0)
        {
            settings.Providers = AppSettings.CreateDefault().Providers;
        }

        if (_protector.IsProtected(settings.Auth.ClientSecret))
        {
            settings.Auth = settings.Auth with
            {
                ClientSecret = _protector.Unprotect(settings.Auth.ClientSecret)
            };
        }

        return Task.FromResult(settings);
    }

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        // The lab client secret never reaches the settings JSON in clear text. Provider keys are
        // not persisted at all; they resolve from environment variables at call time.
        var persisted = _protector.IsProtected(settings.Auth.ClientSecret) ||
                        string.IsNullOrEmpty(settings.Auth.ClientSecret)
            ? settings
            : settings with
            {
                Auth = settings.Auth with { ClientSecret = _protector.Protect(settings.Auth.ClientSecret!) }
            };

        Execute(
            "INSERT OR REPLACE INTO settings(key, value) VALUES ('app',$value)",
            ("$value", JsonSerializer.Serialize(persisted, Json)));

        return Task.CompletedTask;
    }

    // ---------------- Customer tenants (MSP) ----------------

    public Task SaveAsync(TenantProfile profile, CancellationToken cancellationToken = default)
    {
        var persisted = _protector.IsProtected(profile.Auth.ClientSecret) ||
                        string.IsNullOrEmpty(profile.Auth.ClientSecret)
            ? profile
            : profile with
            {
                Auth = profile.Auth with { ClientSecret = _protector.Protect(profile.Auth.ClientSecret!) }
            };

        Execute(
            "INSERT OR REPLACE INTO tenant_profiles(tenant_id, display_name, updated_utc, payload) VALUES ($id,$name,$updated,$payload)",
            ("$id", profile.TenantId),
            ("$name", profile.DisplayName),
            ("$updated", Iso(profile.UpdatedUtc)),
            ("$payload", JsonSerializer.Serialize(persisted, Json)));

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TenantProfile>> ListAsync(CancellationToken cancellationToken = default)
    {
        var profiles = new List<TenantProfile>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload FROM tenant_profiles ORDER BY display_name COLLATE NOCASE";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var profile = Deserialize<TenantProfile>(reader.GetString(0));
            if (profile is null) continue;

            if (_protector.IsProtected(profile.Auth.ClientSecret))
            {
                profile = profile with
                {
                    Auth = profile.Auth with
                    {
                        ClientSecret = _protector.Unprotect(profile.Auth.ClientSecret)
                    }
                };
            }

            profiles.Add(profile);
        }

        return Task.FromResult<IReadOnlyList<TenantProfile>>(profiles);
    }

    public Task DeleteAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        Execute("DELETE FROM tenant_profiles WHERE tenant_id=$id", ("$id", tenantId));
        return Task.CompletedTask;
    }

    // ---------------- Explicit interface implementations ----------------
    // Several ports share a shape but differ by return type, so they are bound explicitly.

    Task<AssessmentResult?> IAssessmentStore.GetLatestAsync(string tenantId, CancellationToken cancellationToken) =>
        GetLatestAssessmentAsync(tenantId, cancellationToken);

    Task<IReadOnlyList<AssessmentResult>> IAssessmentStore.ListAsync(string tenantId, int take, CancellationToken cancellationToken) =>
        ListAssessmentsAsync(tenantId, take, cancellationToken);

    Task<IReadOnlyList<ChangePlan>> IChangePlanStore.ListAsync(string tenantId, int take, CancellationToken cancellationToken) =>
        ListPlansAsync(tenantId, take, cancellationToken);

    Task<ConfigurationBackup?> IBackupStore.GetLatestAsync(string tenantId, CancellationToken cancellationToken) =>
        GetLatestBackupAsync(tenantId, cancellationToken);

    Task<IReadOnlyList<ConfigurationBackup>> IBackupStore.ListAsync(string tenantId, int take, CancellationToken cancellationToken) =>
        ListBackupsAsync(tenantId, take, cancellationToken);

    Task<IReadOnlyList<AiUsageRecord>> IAiUsageStore.ListAsync(string? providerId, int take, CancellationToken cancellationToken) =>
        ListUsageAsync(providerId, take, cancellationToken);

    Task<AiUsageTotals> IAiUsageStore.GetTotalsAsync(CancellationToken cancellationToken) =>
        GetUsageTotalsAsync(cancellationToken);

    // ---------------- Helpers ----------------

    private void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        command.ExecuteNonQuery();
    }

    private string? Scalar(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var result = command.ExecuteScalar();
        return result is null or DBNull ? null : Convert.ToString(result, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Evidence, plans, approvals and backups are encrypted with DPAPI before they reach the file.
    /// Rows written by earlier versions have no prefix and are read unchanged; the next save
    /// encrypts them. Tenant ids, timestamps and scores stay in columns for indexed queries.
    /// </summary>
    private string ProtectPayload(string json) =>
        _protector.IsProtected(json) ? json : _protector.Protect(json);

    private string? UnprotectPayload(string? value) =>
        _protector.Unprotect(value);

    private static T? Deserialize<T>(string? payload) where T : class =>
        string.IsNullOrWhiteSpace(payload) ? null : JsonSerializer.Deserialize<T>(payload, Json);

    private static string Iso(DateTimeOffset value) => value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
}
