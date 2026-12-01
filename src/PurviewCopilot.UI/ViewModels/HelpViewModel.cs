using System.Collections.ObjectModel;
using System.Windows.Input;
using PurviewCopilot.Application.Guidance;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

public sealed class HelpViewModel : PageViewModel
{
    private string _search = string.Empty;
    private HelpTopic? _selected;

    public HelpViewModel()
    {
        _selected = Topics.FirstOrDefault();
        ApplyFilterCommand = new RelayCommand(ApplyFilter);
    }

    public override string Title => "Help Center";
    public override string Subtitle => "Plain-language explanations of every capability this tool assesses.";

    public ObservableCollection<HelpTopic> Filtered { get; } = new();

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

    public ICommand ApplyFilterCommand { get; }

    public static IReadOnlyList<HelpTopic> Topics => HelpCatalog.Topics;

    public void ApplyFilter()
    {
        Filtered.Clear();

        foreach (var topic in HelpCatalog.Filter(Search))
        {
            Filtered.Add(topic);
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
