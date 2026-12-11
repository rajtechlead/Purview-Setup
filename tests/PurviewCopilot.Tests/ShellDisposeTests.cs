using PurviewCopilot.UI.Mvvm;
using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The pages live as long as the shell, so the shell is the one place that can release a page's
/// tokens. The shell needs WPF types, so this test drives the helper its Dispose calls.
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
    public void DisposingTheShellDisposesThePage()
    {
        var page = new DisposablePage();
        var plain = new PlainPage();

        PageDisposer.DisposeAll(new PageViewModel[] { page, plain });

        Assert.True(page.Disposed);
    }
}
