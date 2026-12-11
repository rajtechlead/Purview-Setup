using PurviewCopilot.Domain;
using PurviewCopilot.UI;
using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// Built-in providers are gone: the owner reported them as unusable, so a provider is now always typed
/// by hand. These tests drive the view model directly, so the add path and its rules are proved
/// without the WPF window.
/// </summary>
public class SettingsProviderTests
{
    // Only the provider list is exercised; every other dependency stays unused.
    private static SettingsViewModel ViewModel() =>
        new(null!, null!, new SettingsViewModel.SettingsServices(null!, null!, null!, null!, null!, null!, null!, new NoThemeSwitch()));

    private sealed class NoThemeSwitch : IThemeController
    {
        public ThemeSwitchResult Apply(AppTheme theme) => ThemeSwitchResult.Ok;
    }

    private static SettingsViewModel WithProvider(
        string name = "Contoso gateway",
        string endpoint = "https://gateway.contoso.example/v1",
        string model = "gpt-4o-mini",
        string keyRef = "CONTOSO_AI_KEY",
        bool isLocal = false)
    {
        var viewModel = ViewModel();
        viewModel.NewProviderName = name;
        viewModel.NewProviderEndpoint = endpoint;
        viewModel.NewProviderModel = model;
        viewModel.NewProviderApiKeyRef = keyRef;
        viewModel.NewProviderIsLocal = isLocal;
        viewModel.AddCustomProviderCommand.Execute(null);
        return viewModel;
    }

    [Fact]
    public void AddingAProviderKeepsTheTypedEndpointModelAndKeyVariable()
    {
        var viewModel = WithProvider();

        var added = Assert.Single(viewModel.Providers);
        Assert.Equal("Contoso gateway", added.DisplayName);
        Assert.Equal("https://gateway.contoso.example/v1", added.Endpoint);
        Assert.Equal("gpt-4o-mini", added.Model);
        Assert.Equal("CONTOSO_AI_KEY", added.Descriptor.ApiKeyRef);
        Assert.True(added.Enabled);
        Assert.Contains("Added custom provider Contoso gateway", viewModel.ProviderStatus);
    }

    [Fact]
    public void AddingAProviderWithoutAModelIsRefused()
    {
        var viewModel = WithProvider(model: "   ");

        Assert.Empty(viewModel.Providers);
        Assert.Contains("A name, model and absolute endpoint are required", viewModel.ProviderStatus);
    }

    [Fact]
    public void AddingAProviderRejectsAnEndpointThatIsNotHttps()
    {
        var viewModel = WithProvider(endpoint: "http://gateway.contoso.example/v1");

        Assert.Empty(viewModel.Providers);
        Assert.Contains("Non-local providers must use HTTPS", viewModel.ProviderStatus);
    }

    [Fact]
    public void ALocalProviderMayUsePlainHttpOnLoopback()
    {
        var viewModel = WithProvider(
            name: "Local gateway", endpoint: "http://localhost:11434", model: "llama3.1",
            keyRef: string.Empty, isLocal: true);

        var added = Assert.Single(viewModel.Providers);
        Assert.True(added.IsLocal);
        Assert.Equal("http://localhost:11434", added.Endpoint);
        Assert.Equal(string.Empty, added.Descriptor.ApiKeyRef);
    }

    [Fact]
    public void ASecondProviderWithTheSameNameGetsItsOwnId()
    {
        var viewModel = WithProvider();

        // The form clears after an add, so the same values are typed again.
        viewModel.NewProviderName = "Contoso gateway";
        viewModel.NewProviderEndpoint = "https://gateway.contoso.example/v1";
        viewModel.NewProviderModel = "gpt-4o-mini";
        viewModel.AddCustomProviderCommand.Execute(null);

        Assert.Equal(2, viewModel.Providers.Count);
        Assert.NotEqual(viewModel.Providers[0].Descriptor.Id, viewModel.Providers[1].Descriptor.Id);
        Assert.Equal(1, viewModel.Providers[0].Descriptor.Priority);
        Assert.Equal(2, viewModel.Providers[1].Descriptor.Priority);
    }

    [Fact]
    public void AddingTheSameProviderTwiceGivesTheSecondACopyIdAndLeavesTheFirstAlone()
    {
        var viewModel = WithProvider();
        var firstId = viewModel.Providers[0].Descriptor.Id;
        var firstEndpoint = viewModel.Providers[0].Endpoint;
        var firstModel = viewModel.Providers[0].Model;

        // The form clears after an add, so the same name and endpoint are typed again.
        viewModel.NewProviderName = "Contoso gateway";
        viewModel.NewProviderEndpoint = "https://gateway.contoso.example/v1";
        viewModel.NewProviderModel = "gpt-4o-mini";
        viewModel.AddCustomProviderCommand.Execute(null);

        Assert.Equal(2, viewModel.Providers.Count);

        // The first row keeps its id, endpoint, model and place.
        Assert.Equal(firstId, viewModel.Providers[0].Descriptor.Id);
        Assert.Equal("contoso-gateway", firstId);
        Assert.Equal(firstEndpoint, viewModel.Providers[0].Endpoint);
        Assert.Equal(firstModel, viewModel.Providers[0].Model);
        Assert.Equal(1, viewModel.Providers[0].Descriptor.Priority);

        // The second row takes the first free copy id and the same typed values.
        Assert.Equal("contoso-gateway-copy-2", viewModel.Providers[1].Descriptor.Id);
        Assert.Equal("Contoso gateway", viewModel.Providers[1].DisplayName);
        Assert.Equal("https://gateway.contoso.example/v1", viewModel.Providers[1].Endpoint);
        Assert.Equal(2, viewModel.Providers[1].Descriptor.Priority);
    }
}
