namespace PurviewCopilot.UI.Mvvm;

using PurviewCopilot.UI.ViewModels;

/// <summary>
/// Releases the pages that hold a token. It lives apart from the shell so the rule can be tested
/// without a WPF window, because the shell itself needs WPF types.
/// </summary>
internal static class PageDisposer
{
    /// <summary>Disposes every page that is <see cref="IDisposable"/>, and skips the rest.</summary>
    public static void DisposeAll(IEnumerable<PageViewModel> pages)
    {
        foreach (var page in pages.OfType<IDisposable>())
        {
            page.Dispose();
        }
    }
}
