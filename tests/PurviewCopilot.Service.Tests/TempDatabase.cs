namespace PurviewCopilot.Service.Tests;

/// <summary>
/// Deterministic cleanup for a temporary SQLite database file. Test connections are unpooled, so
/// disposal releases the handle; the retry absorbs a virus scanner or indexer holding it briefly.
/// </summary>
internal static class TempDatabase
{
    public static void Delete(string path, int attempts = 100)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < attempts)
            {
                Thread.Sleep(100);
            }
        }
    }
}
