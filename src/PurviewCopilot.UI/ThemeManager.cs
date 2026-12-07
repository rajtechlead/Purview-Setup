using System.Windows;
using System.Windows.Media;
using PurviewCopilot.Domain;

namespace PurviewCopilot.UI;

/// <summary>
/// Applies the dark or light palette at runtime by recolouring the shared theme brushes. Every view
/// uses those brushes, so one swap restyles the shell and all pages without re-creating a window.
/// </summary>
public static class ThemeManager
{
    public static AppTheme Current { get; private set; } = AppTheme.Dark;

    private static readonly IReadOnlyDictionary<AppTheme, IReadOnlyDictionary<string, string>> Palettes =
        new Dictionary<AppTheme, IReadOnlyDictionary<string, string>>
        {
            [AppTheme.Dark] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["BgBrush"] = "#0B1220",
                ["SurfaceBrush"] = "#131C2E",
                ["SurfaceAltBrush"] = "#1A2538",
                ["LineBrush"] = "#24334C",
                ["AccentBrush"] = "#4CC2FF",
                ["AccentDeepBrush"] = "#1F6FEB",
                ["OkBrush"] = "#2ECC71",
                ["WarnBrush"] = "#F5B041",
                ["BadBrush"] = "#EC5F52",
                ["InkBrush"] = "#E8EEFC",
                ["MutedBrush"] = "#93A6C4",
                ["NavBrush"] = "#0A101C",
                ["NavHoverBrush"] = "#1B2740",
                ["ButtonHoverBrush"] = "#22314A",
                ["SelectionBrush"] = "#1D2C46",
                ["ItemHoverBrush"] = "#182440"
            },
            [AppTheme.Light] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["BgBrush"] = "#F4F6FA",
                ["SurfaceBrush"] = "#FFFFFF",
                ["SurfaceAltBrush"] = "#E9EEF6",
                ["LineBrush"] = "#C9D4E4",
                ["AccentBrush"] = "#0B63C5",
                ["AccentDeepBrush"] = "#0B4FA0",
                ["OkBrush"] = "#146B33",
                ["WarnBrush"] = "#8A5300",
                ["BadBrush"] = "#B3261E",
                ["InkBrush"] = "#101A2E",
                ["MutedBrush"] = "#4C5B73",
                ["NavBrush"] = "#FFFFFF",
                ["NavHoverBrush"] = "#E9EEF6",
                ["ButtonHoverBrush"] = "#DCE4F1",
                ["SelectionBrush"] = "#D6E4F8",
                ["ItemHoverBrush"] = "#E3EAF5"
            }
        };

    /// <summary>System follows the Windows app theme; anything else is applied as chosen.</summary>
    public static AppTheme Resolve(AppTheme requested) =>
        requested == AppTheme.System ? (IsSystemLightTheme() ? AppTheme.Light : AppTheme.Dark) : requested;

    public static void Apply(AppTheme requested)
    {
        var theme = Resolve(requested);
        Current = theme;

        var application = System.Windows.Application.Current;
        if (application is null) return;

        foreach (var (key, hex) in Palettes[theme])
        {
            if (application.Resources[key] is not SolidColorBrush brush) continue;

            var color = (Color)ColorConverter.ConvertFromString(hex);
            if (brush.IsFrozen)
            {
                application.Resources[key] = new SolidColorBrush(color);
            }
            else
            {
                brush.Color = color;
            }
        }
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
