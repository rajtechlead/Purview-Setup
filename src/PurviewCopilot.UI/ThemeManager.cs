using System.Windows;
using System.Windows.Media;
using PurviewCopilot.Domain;

namespace PurviewCopilot.UI;

/// <summary>
/// Applies the dark or light palette at runtime by recolouring the shared theme brushes. Every view
/// uses those brushes, so one swap restyles the shell and all pages without re-creating a window.
/// The palette lives once, in <c>Styles/Theme.xaml</c>: it defines the dark colours plus their
/// <c>Light*</c> counterparts, and this class only moves them onto the brushes.
/// </summary>
public static class ThemeManager
{
    /// <summary>
    /// <see cref="Applied"/> is false when a brush could not be recoloured; <see cref="Problem"/> says
    /// what stopped the palette, in words an operator can act on. Switching the theme never throws,
    /// because it runs during start-up where an exception would close the app.
    /// </summary>
    public sealed record ThemeApplyResult(bool Applied, string? Problem)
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
    public static AppTheme Resolve(AppTheme requested) =>
        requested == AppTheme.System ? (IsSystemLightTheme() ? AppTheme.Light : AppTheme.Dark) : requested;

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
            Current = theme;
            return ThemeApplyResult.Ok;
        }

        var prefix = theme == AppTheme.Light ? "Light" : string.Empty;
        var frozen = new List<string>();

        try
        {
            foreach (var (brushKey, colorKey) in Palette)
            {
                if (Find(application.Resources, prefix + colorKey) is not Color color) continue;
                if (Find(application.Resources, brushKey) is not SolidColorBrush brush) continue;

                // Views hold these brushes through StaticResource, so only recolouring the same
                // instance reaches them. Theme.xaml declares po:Freeze="False" for that reason; a
                // frozen brush cannot be recoloured, so report it instead of throwing mid-start-up.
                if (brush.IsFrozen)
                {
                    frozen.Add(brushKey);
                    continue;
                }

                brush.Color = color;
            }
        }
        catch (Exception ex)
        {
            return new ThemeApplyResult(false, $"the palette could not be recoloured ({ex.Message}).");
        }

        if (frozen.Count > 0)
        {
            return new ThemeApplyResult(false,
                $"{string.Join(", ", frozen)} {(frozen.Count == 1 ? "is" : "are")} frozen, so the palette did not switch. " +
                "Add po:Freeze=\"False\" in Styles/Theme.xaml and restart the app.");
        }

        Current = theme;
        return ThemeApplyResult.Ok;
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
