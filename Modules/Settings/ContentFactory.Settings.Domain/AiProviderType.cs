namespace ContentFactory.Settings.Domain;

public enum AiProviderType
{
    Gemini,
    OpenAI,
    Claude,
    DeepSeek,

    /// <summary>Any server speaking the OpenAI API at a user-given base URL (OpenRouter, Groq, local Ollama…).</summary>
    OpenAICompatible,
}
