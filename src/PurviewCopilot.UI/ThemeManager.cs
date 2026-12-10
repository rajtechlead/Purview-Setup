using System.Windows;
using System.Windows.Media;
using PurviewCopilot.Domain;

namespace PurviewCopilot.UI;

/// <summary>
/// Applies the dark or light palette at runtime by replacing the themed brushes in the theme
/// dictionary. Views and styles use <c>DynamicResource</c>, so a replacement reaches the screen.
/// The palette lives once, in <c>Styles/Theme.xaml</c>: it defines the dark colours plus their
/// <c>Light*</c> counterparts, and this class only moves them onto the brushes.
/// </summary>
public static class ThemeManager
{
    /// <summary>Adapts <see cref="ThemeManager"/> to the view model's palette seam.</summary>
    public sealed class Controller : IThemeController
    {
        // Explicit implementation: a plain Apply() here would shadow ThemeManager.Apply (S3218).
        ThemeSwitchResult IThemeController.Apply(AppTheme theme)
        {
            var result = ThemeManager.Apply(theme);
            return new ThemeSwitchResult(result.Applied, result.Problem, result.Detail);
        }
    }

    /// <summary>
    /// <see cref="Applied"/> is false when a brush could not be replaced; <see cref="Problem"/> says
    /// what stopped the palette, in words an operator can act on. Switching the theme never throws,
    /// because it runs during start-up where an exception would close the app.
    /// </summary>
    public sealed record ThemeApplyResult(bool Applied, string? Problem, string? Detail = null)
    {
        public static ThemeApplyResult Ok { get; } = new(true, null);
    }

    /// <summary>Brush key and the colour key (without the <c>Light</c> prefix) that feeds it.</summary>
    private static readonly (string Brush, string Color)[] Palette =
    [
        ("BgBrush", "BgColor"),
        ("SurfaceBrush", "SurfaceColor"),
        ("SurfaceAltBrush", "SurfaceAltColor"),
        ("LineBrush", "LineColor"),
        ("AccentBrush", "AccentColor"),
        ("AccentDeepBrush", "AccentDeepColor"),
        ("OkBrush", "OkColor"),
        ("WarnBrush", "WarnColor"),
        ("BadBrush", "BadColor"),
        ("InkBrush", "InkColor"),
        ("MutedBrush", "MutedColor"),
        ("NavBrush", "NavColor"),
        ("NavHoverBrush", "NavHoverColor"),
        ("ButtonHoverBrush", "ButtonHoverColor"),
        ("SelectionBrush", "SelectionColor"),
        ("ItemHoverBrush", "ItemHoverColor")
    ];

    public static AppTheme Current { get; private set; } = AppTheme.Dark;

    /// <summary>System follows the Windows app theme; anything else is applied as chosen.</summary>
    public static AppTheme Resolve(AppTheme requested)
    {
        if (requested != AppTheme.System) return requested;

        return IsSystemLightTheme() ? AppTheme.Light : AppTheme.Dark;
    }

    public static ThemeApplyResult Apply(AppTheme requested)
    {
        AppTheme theme;
        try
        {
            theme = Resolve(requested);
        }
        catch (Exception ex)
        {
            return new ThemeApplyResult(false, $"the Windows theme could not be read ({ex.Message}).");
        }

        var application = System.Windows.Application.Current;
        if (application is null)
        {
            // Silent success here is what makes a dead theme switch look applied, so say it instead.
            return new ThemeApplyResult(false, "the application is not running, so the palette could not be applied.");
        }

        var prefix = theme == AppTheme.Light ? "Light" : string.Empty;
        var missing = new List<string>();

        try
        {
            foreach (var (brushKey, colorKey) in Palette)
            {
                if (Find(application.Resources, prefix + colorKey) is not Color color)
                {
                    missing.Add(prefix + colorKey);
                    continue;
                }

                // WPF freezes a brush that a sealed Style setter or ControlTemplate holds, so writing
                // into the old instance can throw or do nothing. A replacement under the same key is
                // what DynamicResource follows; the write-in-place below only helps references that
                // still hold an unfrozen instance.
                var owner = Owner(application.Resources, brushKey);
                if (owner is null)
                {
                    missing.Add(brushKey);
                    continue;
                }

                if (owner[brushKey] is SolidColorBrush existing && !existing.IsFrozen && existing.Color == color)
                {
                    continue;
                }

                owner[brushKey] = new SolidColorBrush(color);
            }
        }
        catch (Exception ex)
        {
            return new ThemeApplyResult(false, $"the palette could not be replaced ({ex.Message}).");
        }

        if (missing.Count > 0)
        {
            return new ThemeApplyResult(false,
                $"{string.Join(", ", missing)} {(missing.Count == 1 ? "is" : "are")} missing from Styles/Theme.xaml, " +
                "so the palette did not switch.");
        }

        Current = theme;

        // Read the palette back from the dictionary the views look up, so the page can show what the
        // application now holds. A colour that is still the old one means a second copy of the theme
        // dictionary is in play; the right colour with no repaint means a rendering problem.
        var applied = Find(application.Resources, "BgBrush") is SolidColorBrush brush
            ? $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}"
            : "unknown";

        return new ThemeApplyResult(true, null, $"window background {applied}");
    }

    /// <summary>The palette lives in the theme dictionary, which the app merges rather than copies.</summary>
    private static object? Find(ResourceDictionary resources, object key)
    {
        if (resources.Contains(key)) return resources[key];

        foreach (var merged in resources.MergedDictionaries)
        {
            if (Find(merged, key) is { } value) return value;
        }

        return null;
    }

    /// <summary>The dictionary that owns the key, so the replacement lands where lookups will see it.</summary>
    private static ResourceDictionary? Owner(ResourceDictionary resources, object key)
    {
        if (resources.Contains(key)) return resources;

        foreach (var merged in resources.MergedDictionaries)
        {
            if (Owner(merged, key) is { } found) return found;
        }

        return null;
    }

    private static bool IsSystemLightTheme()
    {
        try
        {
            using var personalize = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");

            return personalize?.GetValue("AppsUseLightTheme") is int useLight && useLight > 0;
        }
        catch
        {
            // A locked-down or missing key simply falls back to the product default.
            return false;
        }
    }
}
