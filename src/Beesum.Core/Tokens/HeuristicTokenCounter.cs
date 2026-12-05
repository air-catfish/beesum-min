using Beesum.Core.Abstractions;

namespace Beesum.Core.Tokens;

/// <summary>
/// Rough token estimate: <c>(length + 2) / 3</c>. Latin text is near four characters
/// per token; Cyrillic and CJK are closer to two or three. Dividing by three
/// over-estimates Latin, which is the safer direction for context limits.
/// </summary>
internal sealed class HeuristicTokenCounter : ITokenCounter
{
    /// <inheritdoc />
    public string Id => "heuristic";

    /// <inheritdoc />
    public int Count(string text) =>
        string.IsNullOrEmpty(text) ? 0 : (text.Length + 2) / 3;
}
