using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using PurviewCopilot.Application.Guidance;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

public sealed class HelpViewModel : PageViewModel
{
    private string _search = string.Empty;
    private string _selectedModule = AllModules;
    private HelpTopic? _selected;

    public const string AllModules = "All modules";

    public HelpViewModel()
    {
        _selected = HelpCatalog.Topics.FirstOrDefault();
        OpenReferenceCommand = new RelayCommand(OpenReference);
        Modules.Add(AllModules);
        foreach (var module in LearnReferenceCatalog.ModulesWithReferences) Modules.Add(module);
    }

    public override string Title => "Help Center";
    public override string Subtitle => "Plain-language explanations of every capability this tool assesses.";

    public ObservableCollection<HelpTopic> Filtered { get; } = new();

    /// <summary>The maintained Microsoft Learn catalogue, filtered by the same search box.</summary>
    public ObservableCollection<LearnReferenceRow> References { get; } = new();

    public ICommand OpenReferenceCommand { get; }

    /// <summary>Every assessed module that has Learn links, plus the unfiltered option.</summary>
    public ObservableCollection<string> Modules { get; } = new();

    /// <summary>Narrows the catalogue to one module's official links.</summary>
    public string SelectedModule
    {
        get => _selectedModule;
        set { if (SetProperty(ref _selectedModule, value)) ApplyFilter(); }
    }

    /// <summary>
    /// Selects a module's links when the catalogue offers it, otherwise falls back to all modules.
    /// Returns whether the requested module had references.
    /// </summary>
    public bool ShowModule(string? module)
    {
        if (!string.IsNullOrWhiteSpace(module) && Modules.Contains(module, StringComparer.Ordinal))
        {
            SelectedModule = module;
            return true;
        }

        SelectedModule = AllModules;
        return false;
    }

    /// <summary>Opens a curated reference in the default browser; only catalogue https URLs are accepted.</summary>
    private static void OpenReference(object? parameter)
    {
        if (parameter is not string url) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // A missing or blocked browser must not take the Help page down.
        }
    }

    public string Search
    {
        get => _search;
        set { if (SetProperty(ref _search, value)) ApplyFilter(); }
    }

    public HelpTopic? Selected
    {
        get => _selected;
        set
        {
            if (SetProperty(ref _selected, value)) ApplyReferences();
        }
    }

    public void ApplyFilter()
    {
        Filtered.Clear();

        foreach (var topic in HelpCatalog.Filter(Search))
        {
            Filtered.Add(topic);
        }

        ApplyReferences();

        if (Selected is null || !Filtered.Contains(Selected))
        {
            Selected = Filtered.FirstOrDefault();
        }
    }

    public override Task RefreshAsync()
    {
        ApplyFilter();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Shows the references for the selected topic's category, falling back to the whole catalogue
    /// when that category has no match. The Topics search still spans every field before the
    /// category is applied, so a search can surface a reference from another category.
    /// </summary>
    private void ApplyReferences()
    {
        var module = SelectedModule == AllModules ? null : SelectedModule;

        References.Clear();
        foreach (var reference in LearnReferenceCatalog.ForTopic(Selected?.Category, Search, module))
        {
            References.Add(new LearnReferenceRow(reference, OpenReferenceCommand));
        }
    }
}

/// <summary>
/// One rendered catalogue row. It carries its own command so the Hyperlink, a
/// <see cref="System.Windows.FrameworkContentElement"/>, binds directly to its DataContext instead
/// of searching for a UserControl ancestor, which is not reliable inside an ItemsControl template.
/// </summary>
public sealed record LearnReferenceRow(LearnReference Reference, ICommand OpenCommand)
{
    public string Title => Reference.Title;
    public string Url => Reference.Url;
    public string Summary => Reference.Summary;
    public string Category => Reference.Category;
    public string Module => Reference.Module;
    public string Type => Reference.Type;
    public string Status => Reference.Status;
    public string VerifiedText => Reference.VerifiedText;
}
