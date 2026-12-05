using Beesum.Core.Abstractions;

namespace Beesum.Core.Tokens;

/// <summary>
/// Implements the <c>auto</c> counter selection: Ollama's tokenizer when it is
/// reachable, the calibrated heuristic otherwise. The choice is made once, lazily,
/// on the first count.
/// </summary>
internal sealed class AutoTokenCounter : ITokenCounter
{
    private readonly OllamaTokenCounter _ollama;
    private readonly CalibratedTokenCounter _calibrated;
    private readonly object _gate = new();
    private bool? _useOllama;

    /// <summary>Creates an auto counter from the two candidate counters.</summary>
    /// <param name="ollama">Ollama tokenizer candidate.</param>
    /// <param name="calibrated">Calibrated heuristic candidate.</param>
    public AutoTokenCounter(OllamaTokenCounter ollama, CalibratedTokenCounter calibrated)
    {
        ArgumentNullException.ThrowIfNull(ollama);
        ArgumentNullException.ThrowIfNull(calibrated);
        _ollama = ollama;
        _calibrated = calibrated;
    }

    /// <inheritdoc />
    public string Id => "auto";

    /// <summary>The Ollama candidate, used by the pipeline to decide reachability.</summary>
    public OllamaTokenCounter Ollama => _ollama;

    /// <summary>The calibrated candidate; the pipeline calibrates this when it wins.</summary>
    public CalibratedTokenCounter Calibrated => _calibrated;

    /// <inheritdoc />
    public int Count(string text)
    {
        EnsureResolved();
        return _useOllama == true ? _ollama.Count(text) : _calibrated.Count(text);
    }

    private void EnsureResolved()
    {
        lock (_gate)
        {
            if (_useOllama.HasValue) return;
            _useOllama = _ollama.IsReachable();
        }
    }
}
