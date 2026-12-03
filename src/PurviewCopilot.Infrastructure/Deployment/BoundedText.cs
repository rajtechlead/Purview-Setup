using System.Text;

namespace PurviewCopilot.Infrastructure.Deployment;

/// <summary>
/// Reads a child process's text stream with a hard character cap. Everything beyond the cap is
/// drained and discarded so the child never blocks on a full pipe, and a marker records that the
/// captured text was truncated.
/// </summary>
public static class BoundedText
{
    public const string TruncationMarker = "\n[output truncated]";

    public static async Task<string> ReadAsync(
        TextReader reader,
        int maxCharacters,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCharacters);

        var buffer = new char[8192];
        var text = new StringBuilder(Math.Min(maxCharacters, 8192));
        var truncated = false;

        while (true)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0) break;

            if (text.Length < maxCharacters)
            {
                var take = Math.Min(read, maxCharacters - text.Length);
                text.Append(buffer, 0, take);
                if (take < read) truncated = true;
            }
            else
            {
                truncated = true;
            }
        }

        if (truncated) text.Append(TruncationMarker);
        return text.ToString();
    }
}
