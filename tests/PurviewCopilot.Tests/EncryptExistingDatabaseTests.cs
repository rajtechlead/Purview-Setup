using Microsoft.Data.Sqlite;
using PurviewCopilot.Infrastructure.Data;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The one-time upgrade from a plaintext database covers schema, rows, values and indexes. It runs
/// on any host, so the copy loop is proved here rather than only on a Windows profile.
/// </summary>
public sealed class EncryptExistingDatabaseTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("purview-encrypt").FullName;
    private readonly string _path;
    private readonly string _key = "unit-test-key";

    public EncryptExistingDatabaseTests() => _path = Path.Combine(_directory, "purviewcopilot.db");

    [Fact]
    public void CopiesSchemaRowsAndIndexesIntoTheEncryptedFile()
    {
        CreatePlaintextDatabase();

        SqliteStore.EncryptExistingDatabase(_path, _key);

        Assert.False(EncryptExistingDatabaseLeftFilesBehind());
        using var connection = OpenEncrypted();
        using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM notes";
        Assert.Equal(3L, Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture));

        command.CommandText = "SELECT title FROM notes WHERE id = 2";
        Assert.Equal("second", command.ExecuteScalar() as string);

        command.CommandText = "SELECT extra FROM notes WHERE id = 1";
        Assert.Equal(DBNull.Value, command.ExecuteScalar());

        command.CommandText = "SELECT score FROM notes WHERE id = 3";
        Assert.Equal(3.25, Convert.ToDouble(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture));

        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'ix_notes_title'";
        Assert.Equal(1L, Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void DoesNotTouchAFileThatIsAlreadyEncrypted()
    {
        CreatePlaintextDatabase();
        SqliteStore.EncryptExistingDatabase(_path, _key);
        var before = File.ReadAllBytes(_path);

        SqliteStore.EncryptExistingDatabase(_path, _key);

        Assert.Equal(before, File.ReadAllBytes(_path));
    }

    private void CreatePlaintextDatabase()
    {
        using var connection = new SqliteConnection($"Data Source={_path}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "CREATE TABLE notes (id INTEGER PRIMARY KEY, title TEXT NOT NULL, score REAL, extra TEXT NULL);" +
            "CREATE INDEX ix_notes_title ON notes(title);" +
            "INSERT INTO notes (id, title, score, extra) VALUES (1, 'first', 1.5, NULL);" +
            "INSERT INTO notes (id, title, score, extra) VALUES (2, 'second', 2.0, 'x');" +
            "INSERT INTO notes (id, title, score, extra) VALUES (3, 'third', 3.25, 'y');";
        command.ExecuteNonQuery();
    }

    private SqliteConnection OpenEncrypted()
    {
        var connection = new SqliteConnection(ConnectionString(_path, _key));
        connection.Open();
        return connection;
    }

    private static string ConnectionString(string path, string key) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWrite,
            Password = key,
            Cache = SqliteCacheMode.Private,
            Pooling = false
        }.ToString();

    private bool EncryptExistingDatabaseLeftFilesBehind() =>
        File.Exists(_path + ".encrypting") || File.Exists(_path + ".plaintext-backup");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
