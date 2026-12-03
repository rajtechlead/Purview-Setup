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
    public ObservableCollection<LearnReference> References { get; } = new();

    public ICommand OpenReferenceCommand { get; }

    /// <summary>Every assessed module that has Learn links, plus the unfiltered option.</summary>
    public ObservableCollection<string> Modules { get; } = new();

    /// <summary>Narrows the catalogue to one module's official links.</summary>
    public string SelectedModule
    {
        get => _selectedModule;
        set { if (SetProperty(ref _selectedModule, value)) ApplyFilter(); }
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
        set => SetProperty(ref _selected, value);
    }

    public void ApplyFilter()
    {
        Filtered.Clear();

        foreach (var topic in HelpCatalog.Filter(Search))
        {
            Filtered.Add(topic);
        }

        References.Clear();
        var module = SelectedModule == AllModules ? null : SelectedModule;
        foreach (var reference in LearnReferenceCatalog.Filter(Search, module))
        {
            References.Add(reference);
        }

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
}
