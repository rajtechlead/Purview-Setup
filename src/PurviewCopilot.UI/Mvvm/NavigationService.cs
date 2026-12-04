using PurviewCopilot.UI.ViewModels;

namespace PurviewCopilot.UI.Mvvm;

/// <summary>
/// Lets a module row ask the shell to show the Help Center with that module's Learn links
/// preselected, without every page holding the shell.
/// </summary>
public sealed class NavigationService
{
    /// <summary>Raised when a module wants its Learn references opened in Help.</summary>
    public event Action<string>? ModuleHelpRequested;

    public void OpenModuleHelp(string module) => ModuleHelpRequested?.Invoke(module);
}
