using PurviewCopilot.Application.Abstractions;

namespace PurviewCopilot.Application.Analytics;

/// <summary>
/// Local audit-log investigation workflow: preview a file, import it, persist the encrypted
/// history, filter/drill into events and export evidence. It never opens a tenant connection.
/// </summary>
public sealed class AuditInsightsWorkspace
{
    private readonly IAuditImportStore _store;
    private readonly IClock _clock;

    public AuditInsightsWorkspace(IAuditImportStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    public Task<AuditImportPreview> PreviewAsync(
        string path,
        AuditColumnMapping? mapping = null,
        CancellationToken cancellationToken = default) =>
        AuditLogImporter.PreviewAsync(path, mapping, cancellationToken);

    public async Task<AuditImport> ImportAsync(
        string path,
        AuditColumnMapping? mapping,
        string actor,
        IProgress<AuditImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var events = await AuditLogImporter.ImportAsync(path, mapping, progress, cancellationToken)
            .ConfigureAwait(false);

        var import = new AuditImport(
            Guid.NewGuid(),
            Path.GetFileName(path),
            string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)
                ? AuditFileFormat.Json
                : AuditFileFormat.Csv,
            _clock.UtcNow,
            string.IsNullOrWhiteSpace(actor) ? "unknown" : actor,
            mapping,
            events,
            AuditLogInsights.Analyze(events));

        await _store.SaveAsync(import, cancellationToken).ConfigureAwait(false);
        return import;
    }

    public Task<IReadOnlyList<AuditImportSummary>> HistoryAsync(
        int take = 50,
        CancellationToken cancellationToken = default) =>
        _store.ListImportsAsync(take, cancellationToken);

    public Task<AuditImport?> LoadAsync(Guid id, CancellationToken cancellationToken = default) =>
        _store.GetImportAsync(id, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        _store.DeleteImportAsync(id, cancellationToken);

    public static AuditInsightReport Analyze(
        IEnumerable<AuditEvent> events,
        AuditEventFilter? filter = null,
        AuditInsightOptions? options = null) =>
        AuditLogInsights.Analyze((filter ?? new AuditEventFilter()).Apply(events), options);

    public static string ExportMarkdown(AuditImport import, AuditEventFilter? filter = null)
    {
        var report = filter is null ? import.Report : Analyze(import.Events, filter);
        var markdown = AuditLogInsights.RenderMarkdown(report);
        if (filter is not null && !filter.IsEmpty)
        {
            markdown += $"{Environment.NewLine}## Applied filter{Environment.NewLine}{Environment.NewLine}{filter.Describe()}{Environment.NewLine}";
        }

        return markdown;
    }

    public static string ExportFilteredCsv(AuditImport import, AuditEventFilter? filter = null) =>
        AuditInsightsExport.RenderCsv((filter ?? new AuditEventFilter()).Apply(import.Events));
}
