namespace PurviewCopilot.Tests;

/// <summary>
/// Deterministic cleanup for temporary files and directories: retry the delete because Windows
/// Defender or the search indexer can hold a freshly written file for a few seconds. The last
/// attempt throws rather than leaking silently.
/// </summary>
internal static class TempDirectory
{
    public static void DeleteFile(string path, int attempts = 100)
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
