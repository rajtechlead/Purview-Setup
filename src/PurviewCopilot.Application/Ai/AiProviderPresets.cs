using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Ai;

/// <summary>
/// Built-in providers an operator can connect from Settings without typing a provider definition.
/// A preset is a starting descriptor: the endpoint, model and key reference stay editable through
/// the custom-provider form, and the orchestrator still follows the same priority order.
/// </summary>
public static class AiProviderPresets
{
    public static IReadOnlyList<AiProviderDescriptor> All { get; } = new[]
    {
        Preset("openai", "OpenAI", AiProviderKind.OpenAi, "https://api.openai.com/v1", "gpt-4o-mini", "OPENAI_API_KEY"),
        Preset("azure-openai", "Azure OpenAI", AiProviderKind.AzureOpenAi, "https://YOUR-RESOURCE.openai.azure.com", "gpt-4o-mini", "AZURE_OPENAI_KEY"),
        Preset("anthropic", "Anthropic Claude", AiProviderKind.Anthropic, "https://api.anthropic.com/v1", "claude-3-5-sonnet-latest", "ANTHROPIC_API_KEY"),
        Preset("gemini", "Google Gemini", AiProviderKind.Gemini, "https://generativelanguage.googleapis.com/v1beta", "gemini-1.5-pro", "GEMINI_API_KEY"),
        Preset("deepseek", "DeepSeek", AiProviderKind.DeepSeek, "https://api.deepseek.com/v1", "deepseek-chat", "DEEPSEEK_API_KEY"),
        Preset("grok", "Grok (xAI)", AiProviderKind.Grok, "https://api.x.ai/v1", "grok-2-latest", "XAI_API_KEY"),
        Preset("openrouter", "OpenRouter", AiProviderKind.OpenRouter, "https://openrouter.ai/api/v1", "openai/gpt-4o-mini", "OPENROUTER_API_KEY"),
        Preset("ollama-local", "Ollama (local)", AiProviderKind.Ollama, "http://localhost:11434", "llama3.1", string.Empty, isLocal: true),
        Preset("lm-studio", "LM Studio (local)", AiProviderKind.LmStudio, "http://localhost:1234", "local-model", string.Empty, isLocal: true),
        Preset("open-webui", "Open WebUI (local)", AiProviderKind.OpenWebUi, "http://localhost:3000/api", "local-model", string.Empty, isLocal: true)
    };

    private static AiProviderDescriptor Preset(
        string id,
        string displayName,
        AiProviderKind kind,
        string endpoint,
        string model,
        string apiKeyRef,
        bool isLocal = false) =>
        new(id, displayName, kind, endpoint, model, apiKeyRef, isLocal,
            Enabled: false, Priority: 0, InputCostPer1KTokens: 0, OutputCostPer1KTokens: 0, MaxContextTokens: 8192);
}
