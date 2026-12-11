using PurviewCopilot.UI.Mvvm;
using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The pages live as long as the shell, which hands each one to PageDisposer. The shell needs
/// WPF types, so this test drives the helper directly with a page that records Dispose.
/// </summary>
public class ShellDisposeTests
{
    private sealed class DisposablePage : PageViewModel, IDisposable
    {
        public bool Disposed { get; private set; }
        public override string Title => "Disposable page";
        public override string Subtitle => "Records that it was disposed.";
        public void Dispose() => Disposed = true;
    }

    private sealed class PlainPage : PageViewModel
    {
        public override string Title => "Plain page";
        public override string Subtitle => "Holds nothing to release.";
    }

    [Fact]
    public void PageDisposerDisposesAPageThatImplementsIDisposable()
    {
        var page = new DisposablePage();
        var plain = new PlainPage();

        PageDisposer.DisposeAll(new PageViewModel[] { page, plain });

        Assert.True(page.Disposed);
    }

    /// <summary>
    /// The shell type needs WPF, so the test above cannot build it. This one reads the shell source
    /// and fails if Dispose stops handing the navigation pages to the disposer.
    /// </summary>
    [Fact]
    public void ShellDisposeHandsTheNavigationPagesToTheDisposer()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "PurviewGovernanceCopilot.sln")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var source = File.ReadAllText(Path.Combine(
            root!.FullName, "src", "PurviewCopilot.UI", "ViewModels", "ShellViewModel.cs"));

        Assert.Contains(
            "public void Dispose() => PageDisposer.DisposeAll(Navigation.Select(item => item.Page));",
            source,
            StringComparison.Ordinal);
    }
}
