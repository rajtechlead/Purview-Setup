namespace PurviewCopilot.Tests;

/// <summary>
/// Deterministic cleanup for a temporary directory: retry the delete because Windows Defender or
/// the search indexer can hold a freshly written file for a few seconds. The last attempt throws
/// rather than leaking the directory silently.
/// </summary>
internal static class TempDirectory
{
    public static void Delete(string directory, int attempts = 100)
    {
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
