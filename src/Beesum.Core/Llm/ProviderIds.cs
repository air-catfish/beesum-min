namespace Beesum.Core.Llm;

/// <summary>Canonical ids and aliases for the built-in LLM providers.</summary>
public static class ProviderIds
{
    /// <summary>Returns the cleaned transcript without calling an LLM.</summary>
    public const string TranscriptOnly = "transcript-only";

    /// <summary>Local Ollama server.</summary>
    public const string Ollama = "ollama";

    /// <summary>OpenAI and OpenAI-compatible endpoints.</summary>
    public const string OpenAiCompatible = "openai-compatible";

    /// <summary>Anthropic Messages API.</summary>
    public const string Anthropic = "anthropic";

    /// <summary>Google Gemini API.</summary>
    public const string Gemini = "gemini";

    /// <summary>
    /// Maps user-facing aliases (<c>openai</c>, <c>claude</c>, <c>google</c>) to the
    /// canonical provider ids. Unrecognized ids are returned trimmed and lower-cased.
    /// </summary>
    /// <param name="id">Provider id or alias.</param>
    /// <returns>A canonical id, or the normalized input when it is not an alias.</returns>
    public static string Normalize(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        return id.Trim().ToLowerInvariant() switch
        {
            "openai" => OpenAiCompatible,
            "claude" => Anthropic,
            "google" => Gemini,
            var other => other,
        };
    }
}
