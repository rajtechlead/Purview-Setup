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

    public static void Apply(AppTheme requested)
    {
        var theme = Resolve(requested);
        Current = theme;

        var application = System.Windows.Application.Current;
        if (application is null) return;

        var prefix = theme == AppTheme.Light ? "Light" : string.Empty;
        foreach (var (brushKey, colorKey) in Palette)
        {
            if (Find(application.Resources, prefix + colorKey) is not Color color) continue;
            if (Find(application.Resources, brushKey) is not SolidColorBrush brush) continue;

            // Views hold these brushes through StaticResource, so only recolouring the same instance
            // reaches them. Theme.xaml declares po:Freeze="False" for exactly that reason; a frozen
            // brush here would mean the palette silently stops switching.
            brush.Color = color;
        }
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
