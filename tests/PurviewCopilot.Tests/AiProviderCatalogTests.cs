using System.Net;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Ai;
using Xunit;

namespace PurviewCopilot.Tests;

public class AiProviderCatalogTests
{
    private sealed class Secrets : ISecretResolver
    {
        public List<string> Requested { get; } = new();

        public string? Resolve(string keyReference)
        {
            Requested.Add(keyReference);
            return "test-key";
        }
    }

    private sealed class ChatHandler : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        public string? Authorization { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"choices\":[{\"message\":{\"content\":\"private answer\"}}],\"usage\":{\"prompt_tokens\":7,\"completion_tokens\":3}}")
            };
        }
    }

    private sealed class ModelsHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    [Fact]
    public void Defaults_IncludeTheRequiredHostedPresets()
    {
        var providers = AppSettings.CreateDefault().Providers;

        Assert.Contains(providers, p => p.Id == "azure-openai" && p.Kind == AiProviderKind.AzureOpenAi);
        Assert.Contains(providers, p => p.Id == "openai" && p.Kind == AiProviderKind.OpenAi);
        Assert.Contains(providers, p => p.Id == "anthropic" && p.Kind == AiProviderKind.Anthropic);
        Assert.Contains(providers, p => p.Id == "gemini" && p.Kind == AiProviderKind.Gemini);
    }

    [Fact]
    public async Task CustomProvider_UsesConfiguredEndpointAndKey()
    {
        var handler = new ChatHandler();
        var secrets = new Secrets();
        var factory = new AiProviderFactory(new HttpClient(handler), secrets);
        var descriptor = new AiProviderDescriptor(
            "private-llm", "Private LLM", AiProviderKind.Custom, "https://llm.internal.example/v1",
            "private-model", "PRIVATE_LLM_KEY", IsLocal: false, Enabled: true, Priority: 1,
            InputCostPer1KTokens: 0, OutputCostPer1KTokens: 0, MaxContextTokens: 1_000);

        var provider = Assert.IsType<OpenAiCompatibleProvider>(factory.Create(descriptor));
        var response = await provider.CompleteAsync(new AiRequest("system", "user"));

        Assert.Equal("private answer", response.Content);
        Assert.Equal("https://llm.internal.example/v1/chat/completions", handler.RequestUri?.ToString());
        Assert.Equal("Bearer test-key", handler.Authorization);
        Assert.Contains("\"model\":\"private-model\"", handler.Body);
        Assert.Equal(new[] { "PRIVATE_LLM_KEY" }, secrets.Requested);
    }

    [Fact]
    public async Task LocalProviders_AreMappedAndProbeTheModelsEndpoint()
    {
        var handler = new ModelsHandler();
        var factory = new AiProviderFactory(new HttpClient(handler), new Secrets());
        var kinds = new[] { AiProviderKind.Ollama, AiProviderKind.LmStudio, AiProviderKind.OpenWebUi };

        Assert.Contains(AppSettings.CreateDefault().Providers,
            p => p.Id == "ollama-local" && p.Kind == AiProviderKind.Ollama && p.IsLocal);

        foreach (var kind in kinds)
        {
            var descriptor = new AiProviderDescriptor(
                kind.ToString(), kind.ToString(), kind, "http://localhost:1234", "local-model",
                string.Empty, IsLocal: true, Enabled: true, Priority: 1,
                InputCostPer1KTokens: 0, OutputCostPer1KTokens: 0, MaxContextTokens: 1_000);

            var provider = Assert.IsType<OpenAiCompatibleProvider>(factory.Create(descriptor));
            Assert.True(await provider.IsHealthyAsync());
        }

        Assert.Equal(3, handler.Requests.Count);
        Assert.All(handler.Requests, uri => Assert.EndsWith("/models", uri.AbsolutePath));
    }

    [Fact]
    public void Factory_MapsNativeAndOpenAiCompatibleProviders()
    {
        var factory = new AiProviderFactory(new HttpClient(), new Secrets());
        var expected = new Dictionary<AiProviderKind, Type>
        {
            [AiProviderKind.OpenAi] = typeof(OpenAiCompatibleProvider),
            [AiProviderKind.AzureOpenAi] = typeof(OpenAiCompatibleProvider),
            [AiProviderKind.Anthropic] = typeof(AnthropicProvider),
            [AiProviderKind.Gemini] = typeof(GeminiProvider),
            [AiProviderKind.DeepSeek] = typeof(OpenAiCompatibleProvider),
            [AiProviderKind.Grok] = typeof(OpenAiCompatibleProvider),
            [AiProviderKind.OpenRouter] = typeof(OpenAiCompatibleProvider)
        };

        foreach (var (kind, providerType) in expected)
        {
            var provider = factory.Create(new AiProviderDescriptor(
                kind.ToString(), kind.ToString(), kind, "https://example.test/v1", "model",
                "TEST_KEY", IsLocal: false, Enabled: true, Priority: 1,
                InputCostPer1KTokens: 0, OutputCostPer1KTokens: 0, MaxContextTokens: 1_000));

            Assert.IsType(providerType, provider);
        }
    }
}
