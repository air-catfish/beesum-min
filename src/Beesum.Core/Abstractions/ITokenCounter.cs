namespace Beesum.Core.Abstractions;

/// <summary>
/// Estimates the number of tokens in a piece of text. Implementations range from a
/// cheap character-based heuristic to an actual tokenizer (Ollama) or a heuristic
/// that is calibrated against the token counts a provider reports.
/// </summary>
public interface ITokenCounter
{
    /// <summary>Estimates the token count of <paramref name="text"/>.</summary>
    /// <param name="text">Text to measure; <c>null</c> or empty counts as zero.</param>
    int Count(string text);

    /// <summary>Stable machine identifier of the counter, e.g. <c>heuristic</c>.</summary>
    string Id { get; }
}
