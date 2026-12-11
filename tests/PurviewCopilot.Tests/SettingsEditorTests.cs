using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Approvals;
using PurviewCopilot.Application.Settings;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The Settings view model loads and saves the approval quorum and the AI provider list through these
/// editors, so the load/save mapping is proved without a WPF host.
/// </summary>
public class SettingsEditorTests
{
    private static readonly string[] AllProviderIds =
        { "openai", "anthropic", "azure-openai", "gemini", "ollama-local" };
    private static readonly string[] EnabledProviderIds = { "ollama-local", "openai" };
    private sealed class InMemorySettingsStore : ISettingsStore
    {
        public AppSettings Settings { get; private set; } = AppSettings.CreateDefault();
        public int Saves { get; private set; }

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Settings);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Settings = settings;
            Saves++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void QuorumEditor_LoadsEveryStageFromSettings()
    {
        var settings = AppSettings.CreateDefault();
        settings.ApprovalPolicy = new ApprovalPolicy(2, 3, 4);

        var editor = new ApprovalQuorumEditor().Load(settings);

        Assert.Equal(2, editor.SecurityApprovals);
        Assert.Equal(3, editor.ComplianceApprovals);
        Assert.Equal(4, editor.CabApprovals);
    }

    [Fact]
    public async Task QuorumEditor_SaveWritesTheValidatedPolicyThatReloads()
    {
        var store = new InMemorySettingsStore();
        var settings = await store.LoadAsync();

        var editor = new ApprovalQuorumEditor
        {
            SecurityApprovals = 3,
            ComplianceApprovals = 1,
            CabApprovals = ApprovalPolicy.MaxApprovalsPerStage
        };
        var saved = editor.Save(settings);
        await store.SaveAsync(settings);

        Assert.Equal(new ApprovalPolicy(3, 1, 9), saved);
        Assert.Equal(saved, store.Settings.ApprovalPolicy);

        var reloaded = new ApprovalQuorumEditor().Load(store.Settings);
        Assert.Equal(3, reloaded.SecurityApprovals);
        Assert.Equal(1, reloaded.ComplianceApprovals);
        Assert.Equal(9, reloaded.CabApprovals);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 10, 1)]
    [InlineData(1, 1, -1)]
    public void QuorumEditor_RejectsAnOutOfRangeStageWithoutChangingSettings(int security, int compliance, int cab)
    {
        var settings = AppSettings.CreateDefault();
        var original = settings.ApprovalPolicy;

        var editor = new ApprovalQuorumEditor
        {
            SecurityApprovals = security,
            ComplianceApprovals = compliance,
            CabApprovals = cab
        };

        Assert.Throws<InvalidOperationException>(() => editor.Save(settings));
        Assert.Same(original, settings.ApprovalPolicy);
    }

    [Fact]
    public void ProviderEditor_LoadsThePersistedOrderAsPrioritiesOneToN()
    {
        var settings = AppSettings.CreateDefault();
        settings.Providers = settings.Providers
            .Select(p => p.Id switch
            {
                "openai" => p with { Priority = 5 },
                "ollama-local" => p with { Priority = 30, Enabled = false },
                _ => p with { Priority = 20 }
            })
            .ToList();

        var loaded = new AiProviderListEditor().Load(settings);

        Assert.Equal(Enumerable.Range(1, loaded.Count), loaded.Select(p => p.Priority));
        Assert.Equal("openai", loaded[0].Id);
        Assert.Equal(AllProviderIds,
            loaded.Select(p => p.Id));
        var ollama = loaded.Single(p => p.Id == "ollama-local");
        Assert.False(ollama.Enabled);
        Assert.Equal(loaded.Count, ollama.Priority);
    }

    [Fact]
    public async Task ProviderEditor_SaveAppliesEnableFlagsAndPersistsTheNormalisedOrder()
    {
        var store = new InMemorySettingsStore();
        var settings = await store.LoadAsync();
        var listed = settings.Providers
            .Select(p => p with { Enabled = p.Id is "openai" or "ollama-local" })
            .OrderByDescending(p => p.Id == "gemini")
            .ToList();

        var editor = new AiProviderListEditor();
        var saved = editor.Save(settings, listed);
        await store.SaveAsync(settings);

        var persisted = store.Settings.Providers;
        Assert.Equal(saved.Select(p => p.Id), persisted.Select(p => p.Id));
        Assert.Equal(Enumerable.Range(1, persisted.Count), persisted.Select(p => p.Priority));
        Assert.Equal(EnabledProviderIds, persisted.Where(p => p.Enabled).Select(p => p.Id));

        var reloaded = new AiProviderListEditor().Load(store.Settings);
        Assert.Equal(persisted.Select(p => p.Id), reloaded.Select(p => p.Id));
        Assert.Equal(persisted.Where(p => p.Enabled).Select(p => p.Id),
            reloaded.Where(p => p.Enabled).Select(p => p.Id));
    }

    [Fact]
    public void ProviderEditor_SaveKeepsOnlyTheGivenProviders()
    {
        var settings = AppSettings.CreateDefault();
        var onlyLocal = settings.Providers.Where(p => p.IsLocal).ToList();

        var saved = new AiProviderListEditor().Save(settings, onlyLocal);

        Assert.Single(saved);
        Assert.Equal("ollama-local", settings.Providers.Single().Id);
        Assert.Equal(1, settings.Providers.Single().Priority);
    }
}
