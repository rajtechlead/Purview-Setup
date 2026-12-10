using System.Globalization;
using System.Reflection;
using System.Text.Json;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Guidance;

/// <summary>
/// A curated Microsoft Learn article. Every URL is locale-neutral so Learn serves the reader's
/// language, and <see cref="LastVerified"/> records the day the link was last checked.
/// </summary>
public sealed record LearnReference(
    string Title,
    string Url,
    string Summary,
    string Category,
    string Module,
    string Type,
    string Status,
    DateOnly LastVerified)
{
    public string VerifiedText => LastVerified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>
/// The maintained Microsoft Learn reference catalogue behind the Help Center. The entries live in
/// <c>learn-references.json</c>, embedded in this assembly, so adding a link is a data edit rather
/// than a code change. Each entry names the product module it informs, the page type, its
/// verification status and the date it was last checked. <see cref="Validate"/> performs the
/// offline checks; the URLs themselves were confirmed to respond when the catalogue was compiled.
/// Nothing here fetches a page at run time.
/// </summary>
public static class LearnReferenceCatalog
{
    private const string ResourceName = "PurviewCopilot.Application.Guidance.learn-references.json";

    /// <summary>Maximum age a per-entry verification date may have at review time.</summary>
    public const int MaximumVerificationAgeDays = 365;

    private static readonly Lazy<Catalogue> Loaded = new(Load);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>The day the whole catalogue was last reviewed against learn.microsoft.com.</summary>
    public static DateOnly LastReviewed => Loaded.Value.LastReviewed;

    public static IReadOnlyList<LearnReference> All => Loaded.Value.References;

    public static IReadOnlyList<string> Categories { get; } = new[]
    {
        "Foundations",
        "Information protection",
        "Data protection",
        "Posture",
        "Compliance",
        "Insider risk",
        "AI",
        "Authentication",
        "Graph",
        "Licensing"
    };

    /// <summary>Modules a reference may point at: every assessable module plus the platform and licensing facets.</summary>
    public static IReadOnlyList<string> Modules { get; } = Enum.GetNames<ModuleKey>()
        .Concat(new[] { "Platform", "Licensing" })
        .OrderBy(name => name, StringComparer.Ordinal)
        .ToArray();

    public static IReadOnlyList<string> Types { get; } = new[]
    {
        "Overview", "Concept", "How-to", "Reference", "Licensing", "Troubleshooting"
    };

    /// <summary>Verification state recorded when the link was last checked.</summary>
    public static IReadOnlyList<string> Statuses { get; } = new[]
    {
        "Current", "Moved", "Retired"
    };

    /// <summary>Modules that actually have at least one reference, in display order.</summary>
    public static IReadOnlyList<string> ModulesWithReferences => Modules
        .Where(module => All.Any(reference => string.Equals(reference.Module, module, StringComparison.Ordinal)))
        .ToArray();

    /// <summary>
    /// Case-insensitive search across title, summary, category, module, type, status and URL,
    /// optionally narrowed to one module so every module page has its own links.
    /// </summary>
    public static IReadOnlyList<LearnReference> Filter(string? search, string? module = null)
    {
        IEnumerable<LearnReference> matches = All;

        if (!string.IsNullOrWhiteSpace(module))
        {
            matches = matches.Where(reference => string.Equals(reference.Module, module, StringComparison.OrdinalIgnoreCase));
        }

        if (string.IsNullOrWhiteSpace(search)) return matches.ToArray();

        return matches
            .Where(reference => Contains(reference.Title, search)
                                || Contains(reference.Summary, search)
                                || Contains(reference.Category, search)
                                || Contains(reference.Module, search)
                                || Contains(reference.Type, search)
                                || Contains(reference.Status, search)
                                || Contains(reference.Url, search))
            .ToArray();
    }

    public static IReadOnlyList<LearnReference> ForModule(string? module) => Filter(null, module);

    /// <summary>
    /// The references shown for a Help topic: the catalogue narrowed to the topic's category, or the
    /// whole (search/module filtered) catalogue when neither the category nor the search matches
    /// anything in it, so the panel is never empty for a valid page state.
    /// </summary>
    public static IReadOnlyList<LearnReference> ForTopic(string? category, string? search = null, string? module = null)
    {
        var matches = Filter(search, module);
        if (string.IsNullOrWhiteSpace(category)) return matches;

        var scoped = matches
            .Where(reference => string.Equals(reference.Category, category, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        return scoped.Length > 0 ? scoped : matches;
    }

    public static IReadOnlyList<LearnReference> ForCategory(string? category) =>
        string.IsNullOrWhiteSpace(category)
            ? Array.Empty<LearnReference>()
            : All.Where(reference => string.Equals(reference.Category, category, StringComparison.OrdinalIgnoreCase))
                .ToArray();

    /// <summary>
    /// Offline validation of the loaded catalogue. Returns one message per problem and no messages
    /// when every entry is a well-formed, current, official Learn link. Callers can show the result;
    /// <c>LearnReferenceCatalogTests</c> asserts it is empty.
    /// </summary>
    public static IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        foreach (var reference in All)
        {
            ValidateReference(reference, problems);
        }

        AddDuplicateProblems(problems);
        AddCoverageProblems(problems);
        return problems;
    }

    private static void ValidateReference(LearnReference reference, List<string> problems)
    {
        if (!IsBareLearnUrl(reference.Url))
        {
            problems.Add($"'{reference.Title}' is not a bare HTTPS Microsoft Learn documentation URL: {reference.Url}");
        }

        if (string.IsNullOrWhiteSpace(reference.Title) || string.IsNullOrWhiteSpace(reference.Summary))
        {
            problems.Add($"An entry at {reference.Url} is missing its title or summary.");
        }

        if (!Categories.Contains(reference.Category, StringComparer.Ordinal))
        {
            problems.Add($"'{reference.Title}' uses an unknown category: {reference.Category}");
        }

        if (!Modules.Contains(reference.Module, StringComparer.Ordinal))
        {
            problems.Add($"'{reference.Title}' uses an unknown module: {reference.Module}");
        }

        if (!Types.Contains(reference.Type, StringComparer.Ordinal))
        {
            problems.Add($"'{reference.Title}' uses an unknown type: {reference.Type}");
        }

        if (!Statuses.Contains(reference.Status, StringComparer.Ordinal))
        {
            problems.Add($"'{reference.Title}' uses an unknown status: {reference.Status}");
        }

        if (HasUnusableDate(reference))
        {
            problems.Add($"'{reference.Title}' has an unusable verification date: {reference.VerifiedText}");
        }
    }

    private static bool IsBareLearnUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host == "learn.microsoft.com" &&
        !string.IsNullOrWhiteSpace(uri.AbsolutePath.Trim('/')) &&
        uri.Query.Length == 0 &&
        uri.Fragment.Length == 0;

    private static bool HasUnusableDate(LearnReference reference) =>
        reference.LastVerified == default
        || reference.LastVerified > LastReviewed
        || reference.LastVerified < LastReviewed.AddDays(-MaximumVerificationAgeDays);

    private static void AddDuplicateProblems(List<string> problems)
    {
        foreach (var duplicate in Duplicates(reference => reference.Url))
        {
            problems.Add($"Duplicate URL: {duplicate}");
        }

        foreach (var duplicate in Duplicates(reference => reference.Title))
        {
            problems.Add($"Duplicate title: {duplicate}");
        }
    }

    private static IEnumerable<string> Duplicates(Func<LearnReference, string> key) =>
        All.GroupBy(key, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);

    private static void AddCoverageProblems(List<string> problems)
    {
        if (All.Count == 0) problems.Add("The catalogue is empty.");

        foreach (var category in Categories.Where(category => All.All(r => r.Category != category)))
        {
            problems.Add($"Category '{category}' has no reference.");
        }
    }

    private static bool Contains(string value, string search) =>
        value.Contains(search, StringComparison.OrdinalIgnoreCase);

    private static Catalogue Load()
    {
        var assembly = typeof(LearnReferenceCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded Learn catalogue '{ResourceName}' is missing.");

        var file = JsonSerializer.Deserialize<CatalogueFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("The embedded Learn catalogue is empty or not valid JSON.");

        var reviewed = ParseDate(file.LastReviewed, "lastReviewed");
        var references = file.References
            .Select(entry => new LearnReference(
                entry.Title ?? string.Empty,
                entry.Url ?? string.Empty,
                entry.Summary ?? string.Empty,
                entry.Category ?? string.Empty,
                entry.Module ?? string.Empty,
                entry.Type ?? string.Empty,
                entry.Status ?? string.Empty,
                ParseDate(entry.LastVerified, entry.Title ?? entry.Url ?? "entry")))
            .ToArray();

        return new Catalogue(reviewed, references);
    }

    private static DateOnly ParseDate(string? value, string what) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw new InvalidOperationException($"The Learn catalogue has an invalid date for {what}: '{value}'.");

    private sealed record Catalogue(DateOnly LastReviewed, IReadOnlyList<LearnReference> References);

    private sealed class CatalogueFile
    {
        public string? LastReviewed { get; set; }
        public List<Entry> References { get; set; } = new();
    }

    private sealed class Entry
    {
        public string? Title { get; set; }
        public string? Url { get; set; }
        public string? Summary { get; set; }
        public string? Category { get; set; }
        public string? Module { get; set; }
        public string? Type { get; set; }
        public string? Status { get; set; }
        public string? LastVerified { get; set; }
    }

}
