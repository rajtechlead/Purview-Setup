using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Ai;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Settings;

/// <summary>
/// Loads and saves the ordered AI provider list without a WPF host. Both directions run the same
/// normalisation, so the persisted order is always priorities 1..n — the order the orchestrator
/// tries providers in.
/// </summary>
public sealed class AiProviderListEditor
{
    private IReadOnlyList<AiProviderDescriptor> _providers = Array.Empty<AiProviderDescriptor>();

    /// <summary>The normalised list as loaded or last saved.</summary>
    public IReadOnlyList<AiProviderDescriptor> Providers => _providers;

    /// <summary>Reads the persisted providers into the editor, normalising priority order.</summary>
    public IReadOnlyList<AiProviderDescriptor> Load(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _providers = AiProviderSequence.Normalize(settings.Providers ?? new List<AiProviderDescriptor>());
        return _providers;
    }

    /// <summary>Normalises the given descriptors (including enable flags) and writes them to the document.</summary>
    public IReadOnlyList<AiProviderDescriptor> Save(AppSettings settings, IEnumerable<AiProviderDescriptor> providers)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(providers);

        _providers = AiProviderSequence.Normalize(providers);
        settings.Providers = _providers.ToList();
        return _providers;
    }
}
