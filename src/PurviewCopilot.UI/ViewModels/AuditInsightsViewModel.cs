using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using PurviewCopilot.Application.Analytics;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

public sealed record AuditInsightTopRow(string Kind, string Value, int Count)
{
    public string Display => $"{Value} · {Count}";
}

/// <summary>
/// Offline Audit Insights page. Files are parsed locally; the page never opens a tenant
/// connection and persists only the encrypted import history.
/// </summary>
public sealed class AuditInsightsViewModel : PageViewModel
{
    private readonly AuditInsightsWorkspace _workspace;
    private AuditImport? _current;
    private AuditImportPreview? _preview;
    private AuditEventFilter _activeFilter = new();
    private AuditEvent? _selectedEvent;
    private string _filePath = string.Empty;
    private string _previewSummary = "Choose a Purview Unified Audit Log export (.csv or .json).";
    private string _status = "No audit log imported.";
    private string _importProgress = string.Empty;
    private string _filterText = string.Empty;
    private string _filterUser = string.Empty;
    private string _filterOperation = string.Empty;
    private string _filterWorkload = string.Empty;
    private string _filterFrom = string.Empty;
    private string _filterTo = string.Empty;
    private bool _filterAfterHours;
    private bool _filterSensitive;
    private string _filterSummary = "No filter applied.";
    private string _mappingCreated = string.Empty;
    private string _mappingUser = string.Empty;
    private string _mappingOperation = string.Empty;
    private string _mappingWorkload = string.Empty;
    private string _mappingIp = string.Empty;
    private string _mappingAgent = string.Empty;
    private string _mappingObject = string.Empty;
    private string _summary = "Import a file to see counts, top activity and findings.";
    private bool _busy;

    public AuditInsightsViewModel(AuditInsightsWorkspace workspace)
    {
        _workspace = workspace;

        ChooseFileCommand = new AsyncRelayCommand(ChooseFileAsync, () => !_busy);
        PreviewMappingCommand = new AsyncRelayCommand(PreviewMappingAsync, () => !_busy && FilePath.Length > 0);
        ImportCommand = new AsyncRelayCommand(ImportAsync, () => !_busy && FilePath.Length > 0);
        ApplyFilterCommand = new AsyncRelayCommand(ApplyFilterAsync, () => _current is not null);
        ClearFilterCommand = new AsyncRelayCommand(ClearFilterAsync, () => _current is not null);
        DrillDownCommand = new AsyncRelayCommand(DrillDownAsync);
        FilterTopCommand = new AsyncRelayCommand(FilterTopAsync);
        OpenImportCommand = new AsyncRelayCommand(OpenImportAsync);
        DeleteImportCommand = new AsyncRelayCommand(DeleteImportAsync);
        ExportMarkdownCommand = new AsyncRelayCommand(() => ExportAsync("Markdown (*.md)|*.md", ".md"), () => _current is not null);
        ExportCsvCommand = new AsyncRelayCommand(() => ExportAsync("CSV (*.csv)|*.csv", ".csv"), () => _current is not null);
    }

    public override string Title => "Audit Insights";
    public override string Subtitle => "Investigate an exported Unified Audit Log offline — import, preview, filter, drill down and export.";

    public ObservableCollection<AuditImportSummary> History { get; } = new();
    public ObservableCollection<AuditEvent> PreviewEvents { get; } = new();
    public ObservableCollection<AuditEvent> Events { get; } = new();
    public ObservableCollection<AuditInsightFinding> Findings { get; } = new();
    public ObservableCollection<AuditInsightTopRow> TopOperations { get; } = new();
    public ObservableCollection<AuditInsightTopRow> TopUsers { get; } = new();
    public ObservableCollection<string> AvailableColumns { get; } = new();

    public string FilePath { get => _filePath; private set => SetProperty(ref _filePath, value); }
    public string PreviewSummary { get => _previewSummary; private set => SetProperty(ref _previewSummary, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string ImportProgress { get => _importProgress; private set => SetProperty(ref _importProgress, value); }
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }
    public string FilterSummary { get => _filterSummary; private set => SetProperty(ref _filterSummary, value); }
    public string FilterText { get => _filterText; set => SetProperty(ref _filterText, value); }
    public string FilterUser { get => _filterUser; set => SetProperty(ref _filterUser, value); }
    public string FilterOperation { get => _filterOperation; set => SetProperty(ref _filterOperation, value); }
    public string FilterWorkload { get => _filterWorkload; set => SetProperty(ref _filterWorkload, value); }
    public string FilterFrom { get => _filterFrom; set => SetProperty(ref _filterFrom, value); }
    public string FilterTo { get => _filterTo; set => SetProperty(ref _filterTo, value); }
    public bool FilterAfterHours { get => _filterAfterHours; set => SetProperty(ref _filterAfterHours, value); }
    public bool FilterSensitive { get => _filterSensitive; set => SetProperty(ref _filterSensitive, value); }
    public string MappingCreated { get => _mappingCreated; set => SetProperty(ref _mappingCreated, value); }
    public string MappingUser { get => _mappingUser; set => SetProperty(ref _mappingUser, value); }
    public string MappingOperation { get => _mappingOperation; set => SetProperty(ref _mappingOperation, value); }
    public string MappingWorkload { get => _mappingWorkload; set => SetProperty(ref _mappingWorkload, value); }
    public string MappingIp { get => _mappingIp; set => SetProperty(ref _mappingIp, value); }
    public string MappingAgent { get => _mappingAgent; set => SetProperty(ref _mappingAgent, value); }
    public string MappingObject { get => _mappingObject; set => SetProperty(ref _mappingObject, value); }
    public AuditEvent? SelectedEvent { get => _selectedEvent; set => SetProperty(ref _selectedEvent, value); }
    public bool Busy { get => _busy; private set => SetProperty(ref _busy, value); }

    public ICommand ChooseFileCommand { get; }
    public ICommand PreviewMappingCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ApplyFilterCommand { get; }
    public ICommand ClearFilterCommand { get; }
    public ICommand DrillDownCommand { get; }
    public ICommand FilterTopCommand { get; }
    public ICommand OpenImportCommand { get; }
    public ICommand DeleteImportCommand { get; }
    public ICommand ExportMarkdownCommand { get; }
    public ICommand ExportCsvCommand { get; }

    public override async Task RefreshAsync()
    {
        await LoadHistoryAsync().ConfigureAwait(true);
    }

    private async Task LoadHistoryAsync()
    {
        History.Clear();
        foreach (var item in await _workspace.HistoryAsync().ConfigureAwait(true))
        {
            History.Add(item);
        }
    }

    private async Task ChooseFileAsync()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Audit exports (*.csv;*.json)|*.csv;*.json|CSV (*.csv)|*.csv|JSON (*.json)|*.json|All files (*.*)|*.*",
            Title = "Choose an exported Purview Unified Audit Log"
        };

        if (dialog.ShowDialog() != true) return;

        FilePath = dialog.FileName;
        _preview = null;
        PreviewEvents.Clear();
        AvailableColumns.Clear();
        MappingCreated = MappingUser = MappingOperation = MappingWorkload = string.Empty;
        MappingIp = MappingAgent = MappingObject = string.Empty;

        await PreviewMappingAsync().ConfigureAwait(true);
    }

    private async Task PreviewMappingAsync()
    {
        if (string.IsNullOrWhiteSpace(FilePath)) return;

        Busy = true;
        try
        {
            var mapping = BuildMapping();
            _preview = await _workspace.PreviewAsync(FilePath, mapping).ConfigureAwait(true);
            PreviewSummary = _preview.Summary;
            FillEmptyMapping(_preview.Mapping);
            Fill(AvailableColumns, _preview.Columns);
            Fill(PreviewEvents, _preview.Sample);

            Status = $"{_preview.Format} file selected. Review the preview and mapping, then import.";
        }
        catch (Exception ex)
        {
            Status = $"Preview failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RaiseCommandStates();
        }
    }

    /// <summary>Fills only the mapping boxes the operator left empty, so a typed value wins.</summary>
    private void FillEmptyMapping(AuditColumnMapping? detected)
    {
        if (detected is not { } mapping) return;

        if (string.IsNullOrWhiteSpace(MappingCreated)) MappingCreated = mapping.CreationDateColumn;
        if (string.IsNullOrWhiteSpace(MappingUser)) MappingUser = mapping.UserColumn;
        if (string.IsNullOrWhiteSpace(MappingOperation)) MappingOperation = mapping.OperationColumn;
        if (string.IsNullOrWhiteSpace(MappingWorkload)) MappingWorkload = mapping.WorkloadColumn;
        if (string.IsNullOrWhiteSpace(MappingIp)) MappingIp = mapping.ClientIpColumn;
        if (string.IsNullOrWhiteSpace(MappingAgent)) MappingAgent = mapping.UserAgentColumn;
        if (string.IsNullOrWhiteSpace(MappingObject)) MappingObject = mapping.ObjectIdColumn;
    }

    /// <summary>Replaces a list with the previewed items, in the order the file gives them.</summary>
    private static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    private async Task ImportAsync()
    {
        if (string.IsNullOrWhiteSpace(FilePath)) return;

        Busy = true;
        try
        {
            var mapping = BuildMapping();
            if (_preview?.Format == AuditFileFormat.Csv && mapping is null)
            {
                Status = "Map the creation-date and operation columns before importing this CSV.";
                return;
            }

            var progress = new Progress<AuditImportProgress>(p =>
                ImportProgress = $"Reading {p.EventsRead:N0} event(s) · {p.BytesRead / 1024 / 1024} MB" +
                                 (p.Percent is null ? string.Empty : $" · {p.Percent}%"));

            _current = await _workspace.ImportAsync(FilePath, mapping, Environment.UserName, progress)
                .ConfigureAwait(true);

            Status = $"Imported {_current.Events.Count:N0} event(s) from {_current.SourceFile} at {_current.ImportedUtc:u}. " +
                     "The encrypted import is in history.";
            FilterSummary = "No filter applied.";
            _activeFilter = new();
            FilterText = FilterUser = FilterOperation = FilterWorkload = string.Empty;
            FilterFrom = FilterTo = string.Empty;
            FilterAfterHours = FilterSensitive = false;
            SelectedEvent = null;
            ApplyCurrentFilter();
            await LoadHistoryAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Status = $"Import failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RaiseCommandStates();
        }
    }

    private Task ApplyFilterAsync()
    {
        _activeFilter = BuildFilter();
        ApplyCurrentFilter();
        return Task.CompletedTask;
    }

    private Task ClearFilterAsync()
    {
        FilterText = FilterUser = FilterOperation = FilterWorkload = string.Empty;
        FilterFrom = FilterTo = string.Empty;
        FilterAfterHours = FilterSensitive = false;
        _activeFilter = new();
        ApplyCurrentFilter();
        return Task.CompletedTask;
    }

    private Task DrillDownAsync(object? parameter)
    {
        if (parameter is AuditInsightFinding finding)
        {
            ShowFilter(AuditEventFilter.ForDrillDown(finding));
        }

        return Task.CompletedTask;
    }

    private Task FilterTopAsync(object? parameter)
    {
        if (parameter is AuditInsightTopRow row)
        {
            ShowFilter(row.Kind switch
            {
                "operation" => new AuditEventFilter(Operation: row.Value),
                "user" => new AuditEventFilter(User: row.Value),
                _ => new AuditEventFilter(Text: row.Value)
            });
        }

        return Task.CompletedTask;
    }

    private void ShowFilter(AuditEventFilter filter)
    {
        _activeFilter = filter;
        FilterText = filter.Text;
        FilterUser = filter.User;
        FilterOperation = filter.Operation;
        FilterWorkload = filter.Workload;
        FilterFrom = filter.From?.ToString("u", CultureInfo.InvariantCulture) ?? string.Empty;
        FilterTo = filter.To?.ToString("u", CultureInfo.InvariantCulture) ?? string.Empty;
        FilterAfterHours = filter.AfterHoursOnly;
        FilterSensitive = filter.SensitiveOnly;
        ApplyCurrentFilter();
    }

    private void ApplyCurrentFilter()
    {
        if (_current is null) return;

        var filtered = _activeFilter.Apply(_current.Events);
        var report = AuditLogInsights.Analyze(filtered);

        Events.Clear();
        foreach (var item in filtered.OrderByDescending(e => e.At)) Events.Add(item);
        SelectedEvent = null;

        Findings.Clear();
        foreach (var finding in report.Findings) Findings.Add(finding);

        TopOperations.Clear();
        foreach (var row in report.TopOperations) TopOperations.Add(new AuditInsightTopRow("operation", row.Key, row.Value));
        TopUsers.Clear();
        foreach (var row in report.TopUsers) TopUsers.Add(new AuditInsightTopRow("user", row.Key, row.Value));

        FilterSummary = _activeFilter.IsEmpty
            ? $"No filter applied · showing all {filtered.Count:N0} event(s)."
            : $"{_activeFilter.Describe()} · showing {filtered.Count:N0} event(s).";
        Summary = $"{filtered.Count:N0} event(s) · {report.UserCount:N0} user(s) · {report.IpAddressCount:N0} source IP(s) · " +
                  $"{report.Findings.Count:N0} finding(s)";
    }

    private AuditEventFilter BuildFilter() =>
        new(
            Text: FilterText,
            User: FilterUser,
            Operation: FilterOperation,
            Workload: FilterWorkload,
            From: ParseDate(FilterFrom),
            To: ParseDate(FilterTo),
            AfterHoursOnly: FilterAfterHours,
            SensitiveOnly: FilterSensitive);

    private AuditColumnMapping? BuildMapping()
    {
        if (_preview?.Format == AuditFileFormat.Json) return null;
        if (string.IsNullOrWhiteSpace(MappingCreated) || string.IsNullOrWhiteSpace(MappingOperation))
        {
            return null;
        }

        return new AuditColumnMapping(
            MappingCreated.Trim(),
            MappingUser.Trim(),
            MappingOperation.Trim(),
            MappingWorkload.Trim(),
            MappingIp.Trim(),
            MappingAgent.Trim(),
            MappingObject.Trim());
    }

    private static DateTimeOffset? ParseDate(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;

    private async Task OpenImportAsync(object? parameter)
    {
        if (parameter is not AuditImportSummary summary) return;

        try
        {
            var import = await _workspace.LoadAsync(summary.Id).ConfigureAwait(true);
            if (import is null)
            {
                Status = "That import is no longer available.";
                return;
            }

            _current = import;
            FilePath = import.SourceFile;
            PreviewEvents.Clear();
            AvailableColumns.Clear();
            _activeFilter = new();
            FilterText = FilterUser = FilterOperation = FilterWorkload = string.Empty;
            FilterFrom = FilterTo = string.Empty;
            FilterAfterHours = FilterSensitive = false;
            _preview = null;
            PreviewEvents.Clear();
            AvailableColumns.Clear();
            ApplyCurrentFilter();
            Status = $"Opened encrypted import {import.SourceFile} from {import.ImportedUtc:u}.";
        }
        catch (Exception ex)
        {
            Status = $"Opening the import failed: {ex.Message}";
        }
    }

    private async Task DeleteImportAsync(object? parameter)
    {
        if (parameter is not AuditImportSummary summary) return;

        try
        {
            await _workspace.DeleteAsync(summary.Id).ConfigureAwait(true);
            if (_current?.Id == summary.Id)
            {
                _current = null;
                Events.Clear();
                Findings.Clear();
                TopOperations.Clear();
                TopUsers.Clear();
                Summary = "Import deleted. Import another file to continue.";
                FilterSummary = "No filter applied.";
            }

            Status = $"Deleted {summary.SourceFile} from local import history.";
            await LoadHistoryAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Status = $"Delete failed: {ex.Message}";
        }
    }

    private async Task ExportAsync(string filter, string extension)
    {
        if (_current is null) return;

        var dialog = new SaveFileDialog
        {
            Filter = filter,
            FileName = Path.GetFileNameWithoutExtension(_current.SourceFile) + "-insights" + extension
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var content = extension == ".csv"
                ? AuditInsightsWorkspace.ExportFilteredCsv(_current, _activeFilter)
                : AuditInsightsWorkspace.ExportMarkdown(_current, _activeFilter);

            await File.WriteAllTextAsync(dialog.FileName, content).ConfigureAwait(true);
            Status = $"Saved {dialog.FileName}.";
        }
        catch (Exception ex)
        {
            Status = $"Export failed: {ex.Message}";
        }
    }

    private void RaiseCommandStates()
    {
        foreach (var command in new[] { ChooseFileCommand, PreviewMappingCommand, ImportCommand, ApplyFilterCommand, ClearFilterCommand })
        {
            (command as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }
}
