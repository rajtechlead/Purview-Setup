using Microsoft.Data.Sqlite;

namespace PurviewCopilot.Tests;

/// <summary>
/// Deterministic cleanup for a temporary SQLite database: release pooled handles first, then retry
/// the delete. Windows Defender and the search indexer can hold a freshly written database for a
/// few seconds, so a single delete is not reliable.
/// </summary>
internal static class TempSqliteDirectory
{
    public static void Delete(string directory, int attempts = 100)
    {
        SqliteConnection.ClearAllPools();

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < attempts)
            {
                Thread.Sleep(100);
            }
        }
    }
}
