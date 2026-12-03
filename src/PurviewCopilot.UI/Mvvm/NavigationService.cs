using PurviewCopilot.UI.ViewModels;

namespace PurviewCopilot.UI.Mvvm;

/// <summary>
/// Lets a page ask the shell to show another page. It exists so a module row can open the Help
/// Center with that module's Learn links preselected without every page holding the shell.
/// </summary>
public sealed class NavigationService
{
    /// <summary>Raised when a page wants the shell to navigate to it.</summary>
    public event Action<PageViewModel>? PageRequested;

    /// <summary>Raised when a module wants its Learn references opened in Help.</summary>
    public event Action<string>? ModuleHelpRequested;

    public void Open(PageViewModel page) => PageRequested?.Invoke(page);

    public void OpenModuleHelp(string module) => ModuleHelpRequested?.Invoke(module);
}
