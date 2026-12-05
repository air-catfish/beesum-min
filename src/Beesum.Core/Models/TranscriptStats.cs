namespace Beesum.Core.Models;

/// <summary>
/// Raw-versus-cleaned transcript measurements. The raw side is the subtitle document
/// produced by yt-dlp (WebVTT markup, duplicated rolling-window cues, inline tags); the
/// cleaned side is the transcript the pipeline would send to an LLM.
/// </summary>
/// <param name="RawCharacters">Characters in the raw subtitle document.</param>
/// <param name="RawLines">Lines in the raw subtitle document.</param>
/// <param name="CleanCharacters">Characters in the cleaned plain-text transcript.</param>
/// <param name="CleanLines">Lines in the cleaned plain-text transcript.</param>
public sealed record TranscriptStats(
    int RawCharacters,
    int RawLines,
    int CleanCharacters,
    int CleanLines)
{
    /// <summary>Characters removed by parsing, deduplication and tag stripping.</summary>
    public int SavedCharacters => Math.Max(0, RawCharacters - CleanCharacters);

    /// <summary>Rough token estimate for the raw document (same heuristic as the chunker).</summary>
    public int EstimatedRawTokens => EstimateTokens(RawCharacters);

    /// <summary>Rough token estimate for the cleaned transcript.</summary>
    public int EstimatedCleanTokens => EstimateTokens(CleanCharacters);

    /// <summary>Share of raw characters removed, between 0 and 100.</summary>
    public double SavedPercent =>
        RawCharacters == 0 ? 0 : Math.Round(100.0 * SavedCharacters / RawCharacters, 1);

    /// <summary>Where the transcript came from: <c>captions</c> or <c>whisper</c>.</summary>
    public string Source { get; init; } = "captions";

    /// <summary>Id of the token counter used to estimate tokens.</summary>
    public string CounterId { get; init; } = "heuristic";

    /// <summary>Real prompt token count reported by the provider's first call, when known.</summary>
    public int? PromptTokensActual { get; init; }

    private static int EstimateTokens(int characters) => (characters + 2) / 3;
}
