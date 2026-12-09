using PurviewCopilot.Application.Ai;
using PurviewCopilot.Domain;
using PurviewCopilot.UI;
using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The built-in provider used to be added exactly as the preset defined it, so the endpoint and the key
/// variable could not be changed and Connect had nothing usable to test. These tests drive the view
/// model directly, so the fix is proved without the WPF window.
/// </summary>
public class SettingsProviderTests
{
    // Only the provider list is exercised; every other dependency stays unused.
    private static SettingsViewModel ViewModel() =>
        new(null!, null!, null!, null!, null!, null!, null!, null!, null!, new NoThemeSwitch());

    private sealed class NoThemeSwitch : IThemeController
    {
        public ThemeSwitchResult Apply(AppTheme theme) => ThemeSwitchResult.Ok;
    }

    private static AiProviderDescriptor Preset() =>
        AiProviderPresets.All.Single(preset => preset.Id == "openai");

    [Fact]
    public void AddingABuiltInProviderKeepsTheEditedEndpointModelAndKeyVariable()
    {
        var viewModel = ViewModel();
        var preset = Preset();

        // Choosing the preset fills the editable fields, so the owner starts from a working value.
        viewModel.SelectedBuiltInProvider = preset;
        Assert.Equal(preset.Endpoint, viewModel.NewBuiltInEndpoint);
        Assert.Equal(preset.Model, viewModel.NewBuiltInModel);
        Assert.Equal(preset.ApiKeyRef, viewModel.NewBuiltInKeyRef);

        viewModel.NewBuiltInEndpoint = "https://eu.api.openai.com/v1";
        viewModel.NewBuiltInModel = "gpt-4o";
        viewModel.NewBuiltInKeyRef = "OPENAI_KEY_EU";
        viewModel.AddBuiltInProviderCommand.Execute(null);

        var added = Assert.Single(viewModel.Providers);
        Assert.Equal("openai", added.Descriptor.Id);
        Assert.Equal("https://eu.api.openai.com/v1", added.Descriptor.Endpoint);
        Assert.Equal("gpt-4o", added.Descriptor.Model);
        Assert.Equal("OPENAI_KEY_EU", added.Descriptor.ApiKeyRef);
        Assert.True(added.Descriptor.Enabled);
        Assert.Contains("Added OpenAI", viewModel.ProviderStatus);
    }

    [Fact]
    public void AddingABuiltInProviderRejectsAnEndpointThatIsNotHttps()
    {
        var viewModel = ViewModel();
        viewModel.SelectedBuiltInProvider = Preset();

        viewModel.NewBuiltInEndpoint = "http://api.openai.com/v1";
        viewModel.AddBuiltInProviderCommand.Execute(null);

        Assert.Empty(viewModel.Providers);
        Assert.Contains("absolute HTTPS URL", viewModel.ProviderStatus);
        Assert.Contains("local provider may use HTTP on loopback", viewModel.ProviderStatus);
    }

    [Fact]
    public void ALocalBuiltInProviderMayUsePlainHttpOnLoopback()
    {
        var viewModel = ViewModel();
        viewModel.SelectedBuiltInProvider = AiProviderPresets.All.Single(preset => preset.Id == "ollama-local");

        viewModel.NewBuiltInEndpoint = "http://localhost:11434";
        viewModel.NewBuiltInKeyRef = string.Empty;
        viewModel.AddBuiltInProviderCommand.Execute(null);

        var added = Assert.Single(viewModel.Providers);
        Assert.True(added.Descriptor.IsLocal);
        Assert.Equal("http://localhost:11434", added.Descriptor.Endpoint);
        Assert.Equal(string.Empty, added.Descriptor.ApiKeyRef);
    }
}
