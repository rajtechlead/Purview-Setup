using PurviewCopilot.Domain;

namespace PurviewCopilot.UI;

/// <summary>
/// The outcome of a palette switch, in words a page can show. <paramref name="Detail"/> carries what
/// the theme dictionary holds after the switch, so a screen that did not repaint can be told apart
/// from a switch that never reached the dictionary.
/// </summary>
public sealed record ThemeSwitchResult(bool Applied, string? Problem, string? Detail = null)
{
    public static ThemeSwitchResult Ok { get; } = new(true, null);
}

/// <summary>
/// Applies a palette. The window uses the WPF <c>ThemeManager</c>; tests supply a fake, so the
/// settings view model compiles and runs where WPF cannot load.
/// </summary>
public interface IThemeController
{
    ThemeSwitchResult Apply(AppTheme theme);
}
