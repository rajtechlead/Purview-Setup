using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// UX-07 asked for an accessibility review of the implemented XAML. WPF itself is Windows-only, so
/// the review is guarded statically here: every view must stay well-formed XML, every input keeps an
/// accessible name, every action has a readable label or an explicit automation name, nothing is
/// removed from the tab order, and the theme's text colours stay above the WCAG AA contrast ratio.
/// A live screen-reader run is still a Windows, human task and is not claimed by these tests.
/// </summary>
public class XamlAccessibilityTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static string UiDirectory => Path.Combine(Root, "src", "PurviewCopilot.UI");

    private static IEnumerable<string> ViewFiles() =>
        Directory.EnumerateFiles(Path.Combine(UiDirectory, "Views"), "*.xaml")
            .Concat(new[] { Path.Combine(UiDirectory, "MainWindow.xaml") })
            .OrderBy(path => path, StringComparer.Ordinal);

    private static XDocument Load(string path) => XDocument.Load(path, LoadOptions.SetLineInfo);

    private static IEnumerable<XElement> Descendants(XDocument document, params string[] names) =>
        document.Descendants().Where(element => names.Contains(element.Name.LocalName, StringComparer.Ordinal));

    private static string? Attribute(XElement element, string name) =>
        element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == name)?.Value;

    private static bool HasAccessibleName(XElement element)
    {
        if (!string.IsNullOrWhiteSpace(Attribute(element, "AutomationProperties.Name"))) return true;
        if (!string.IsNullOrWhiteSpace(Attribute(element, "AutomationProperties.LabeledBy"))) return true;

        // A CheckBox, RadioButton or TabItem takes its accessible name from its own text content.
        return !string.IsNullOrWhiteSpace(Attribute(element, "Content")) &&
               element.Name.LocalName is "CheckBox" or "RadioButton" or "TabItem";
    }

    [Fact]
    public void EveryViewIsWellFormedXaml()
    {
        foreach (var path in ViewFiles())
        {
            var document = Load(path);
            Assert.NotNull(document.Root);
        }
    }

    [Fact]
    public void TheThemeSwitchReachesTheScreenAndComboBoxesShowTheirSelection()
    {
        // Two defects hid here. WPF freezes a brush that a sealed Style setter or ControlTemplate
        // holds, so recolouring it in place never reached the screen; the brushes are now replaced
        // and every reference is a DynamicResource, which follows the replacement. A custom ComboBox
        // template that omits ItemTemplateSelector leaves the closed box empty when the combo uses
        // DisplayMemberPath, so that binding must stay in the template.
        string[] palette =
        [
            "BgBrush", "SurfaceBrush", "SurfaceAltBrush", "LineBrush", "AccentBrush", "AccentDeepBrush",
            "OkBrush", "WarnBrush", "BadBrush", "InkBrush", "MutedBrush", "NavBrush", "NavHoverBrush",
            "ButtonHoverBrush", "SelectionBrush", "ItemHoverBrush", "OnAccentBrush"
        ];

        var offenders = new List<string>();
        foreach (var path in ViewFiles()
                     .Concat(Directory.EnumerateFiles(Path.Combine(UiDirectory, "Styles"), "*.xaml"))
                     .Concat(new[] { Path.Combine(UiDirectory, "App.xaml") }))
        {
            var text = File.ReadAllText(path);
            offenders.AddRange(palette
                .Where(key => text.Contains($"{{StaticResource {key}}}", StringComparison.Ordinal))
                .Select(key => $"{Path.GetFileName(path)}: {{StaticResource {key}}}"));
        }

        Assert.Empty(offenders);

        var theme = Load(Path.Combine(UiDirectory, "Styles", "Theme.xaml"));
        var comboBox = Descendants(theme, "Style")
            .Single(style => Attribute(style, "TargetType") == "ComboBox");

        Assert.Contains(comboBox.Descendants(), element => element.Name.LocalName == "Popup");
        Assert.Contains(comboBox.Descendants(), element =>
            element.Name.LocalName == "ContentPresenter" &&
            (Attribute(element, "Content") ?? string.Empty).Contains("SelectionBoxItem", StringComparison.Ordinal) &&
            (Attribute(element, "ContentTemplateSelector") ?? string.Empty).Contains("ItemTemplateSelector", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryInputControlHasAnAccessibleName()
    {
        var missing = new List<string>();

        foreach (var path in ViewFiles())
        {
            foreach (var element in Descendants(Load(path), "TextBox", "ComboBox", "PasswordBox", "Slider", "CheckBox", "RadioButton"))
            {
                if (HasAccessibleName(element)) continue;

                var line = ((System.Xml.IXmlLineInfo)element).LineNumber;
                missing.Add($"{Path.GetFileName(path)}:{line} <{element.Name.LocalName}>");
            }
        }

        Assert.True(missing.Count == 0,
            "These controls expose no accessible name; add AutomationProperties.Name or LabeledBy:" +
            Environment.NewLine + string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void EveryActionHasAReadableLabel()
    {
        var missing = new List<string>();

        foreach (var path in ViewFiles())
        {
            foreach (var button in Descendants(Load(path), "Button"))
            {
                var content = Attribute(button, "Content")?.Trim();
                var named =
                    !string.IsNullOrWhiteSpace(Attribute(button, "AutomationProperties.Name")) ||
                    !string.IsNullOrWhiteSpace(Attribute(button, "AutomationProperties.LabeledBy"));

                // A glyph-only button ("↑", "&#xE72E;") is unreadable to a screen reader on its own.
                var readable = content is { Length: > 2 } && !content.StartsWith("&#", StringComparison.Ordinal);

                if (named || readable) continue;

                var line = ((System.Xml.IXmlLineInfo)button).LineNumber;
                missing.Add($"{Path.GetFileName(path)}:{line} content={content ?? "(none)"}");
            }
        }

        Assert.True(missing.Count == 0,
            "These actions have no readable label; add text content or AutomationProperties.Name:" +
            Environment.NewLine + string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void NothingIsRemovedFromTheKeyboardTabOrder()
    {
        foreach (var path in ViewFiles())
        {
            var document = Load(path);

            foreach (var element in document.Descendants())
            {
                Assert.False(
                    string.Equals(Attribute(element, "IsTabStop"), "False", StringComparison.OrdinalIgnoreCase),
                    $"{Path.GetFileName(path)} removes <{element.Name.LocalName}> from the tab order.");
                Assert.False(
                    string.Equals(Attribute(element, "KeyboardNavigation.TabNavigation"), "None", StringComparison.OrdinalIgnoreCase),
                    $"{Path.GetFileName(path)} disables keyboard navigation on <{element.Name.LocalName}>.");
            }
        }
    }

    [Fact]
    public void ThemeTextColoursMeetWcagAaContrast()
    {
        var theme = Load(Path.Combine(UiDirectory, "Styles", "Theme.xaml"));

        var colours = theme.Descendants()
            .Where(element => element.Name.LocalName == "Color")
            .ToDictionary(
                element => Attribute(element, "Key")!,
                element => element.Value.Trim().TrimStart('#'));

        // Both palettes are checked: the light theme must meet the same floor as the dark one.
        foreach (var prefix in new[] { string.Empty, "Light" })
        {
            var palette = prefix.Length == 0 ? "dark" : "light";

            foreach (var background in new[] { "BgColor", "SurfaceColor", "SurfaceAltColor" })
            {
                var backgroundKey = prefix + background;
                Assert.True(colours.ContainsKey(backgroundKey), $"Theme.xaml no longer defines {backgroundKey}.");

                foreach (var foreground in new[] { "InkColor", "MutedColor", "AccentColor", "OkColor", "WarnColor", "BadColor" })
                {
                    var foregroundKey = prefix + foreground;
                    Assert.True(colours.ContainsKey(foregroundKey), $"Theme.xaml no longer defines {foregroundKey}.");

                    var ratio = ContrastRatio(colours[foregroundKey], colours[backgroundKey]);
                    Assert.True(ratio >= 4.5,
                        $"{palette} theme: {foregroundKey} on {backgroundKey} is {ratio:0.00}:1, below the WCAG AA minimum of 4.5:1.");
                }
            }

            // The primary button paints white text on the deep accent brush.
            var accentKey = prefix + "AccentDeepColor";
            Assert.True(colours.ContainsKey(accentKey), $"Theme.xaml no longer defines {accentKey}.");
            var accentRatio = ContrastRatio("FFFFFF", colours[accentKey]);
            Assert.True(accentRatio >= 4.5, $"{palette} theme: White on {accentKey} is {accentRatio:0.00}:1, below 4.5:1.");
        }

        // Every light-only colour needs its dark counterpart so ThemeManager can always swap back.
        foreach (var key in colours.Keys.Where(key => key.StartsWith("Light", StringComparison.Ordinal)))
        {
            var darkKey = key["Light".Length..];
            Assert.True(colours.ContainsKey(darkKey), $"Theme.xaml defines {key} without a dark-theme {darkKey}.");
        }
    }

    [Fact]
    public void SystemChromeControlsArePaintedWithThemeBrushes()
    {
        var theme = Load(Path.Combine(UiDirectory, "Styles", "Theme.xaml"));
        var styles = theme.Descendants()
            .Where(element => element.Name.LocalName == "Style" && Attribute(element, "TargetType") is not null)
            .ToList();

        string? BrushFor(string target, string property) =>
            styles.Where(style => Attribute(style, "TargetType") == target)
                .SelectMany(style => style.Descendants().Where(element =>
                    element.Name.LocalName == "Setter" && Attribute(element, "Property") == property))
                .Select(setter => Attribute(setter, "Value"))
                .FirstOrDefault();

        // A tooltip and a hyperlink otherwise keep fixed system colours and go unreadable in dark mode.
        // DynamicResource, so a theme switch reaches these chrome controls too.
        Assert.Equal("{DynamicResource SurfaceAltBrush}", BrushFor("ToolTip", "Background"));
        Assert.Equal("{DynamicResource InkBrush}", BrushFor("ToolTip", "Foreground"));
        Assert.Equal("{DynamicResource AccentBrush}", BrushFor("Hyperlink", "Foreground"));
    }

    private static double ContrastRatio(string first, string second)
    {
        var light = RelativeLuminance(first);
        var dark = RelativeLuminance(second);
        var (high, low) = light >= dark ? (light, dark) : (dark, light);
        return (high + 0.05) / (low + 0.05);
    }

    private static double RelativeLuminance(string hex)
    {
        Assert.Matches(new Regex("^[0-9A-Fa-f]{6}$"), hex);

        double Channel(int offset)
        {
            var value = int.Parse(hex.Substring(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }
}
