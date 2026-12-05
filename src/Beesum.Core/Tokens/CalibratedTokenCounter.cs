using Beesum.Core.Abstractions;

namespace Beesum.Core.Tokens;

/// <summary>
/// Starts as the heuristic counter and corrects its characters-per-token ratio once
/// a provider reports a real prompt token count. The corrected ratio is applied to
/// every later estimate in the same run.
/// </summary>
internal sealed class CalibratedTokenCounter : ITokenCounter
{
    private readonly HeuristicTokenCounter _heuristic = new();
    private double _factor = 1.0;

    /// <inheritdoc />
    public string Id => "calibrated";

    /// <summary>
    /// Current correction factor: actual tokens divided by the heuristic estimate of the
    /// same text. <c>1.0</c> before any calibration.
    /// </summary>
    public double CorrectionFactor => _factor;

    /// <summary>
    /// <c>true</c> when the correction factor differs from the heuristic by more than
    /// 15%, which means earlier chunks were sized wrong and the remainder should be
    /// re-chunked.
    /// </summary>
    public bool NeedsRechunk => Math.Abs(_factor - 1.0) > 0.15;

    /// <inheritdoc />
    public int Count(string text)
    {
        var heuristic = _heuristic.Count(text);
        if (heuristic <= 0) return 0;

        var corrected = heuristic * _factor;
        return corrected < 1.0 ? 1 : (int)Math.Ceiling(corrected);
    }

    /// <summary>
    /// Sets the correction factor from one real measurement: <paramref name="actualTokens"/>
    /// tokens were reported for <paramref name="text"/>. Ignores degenerate inputs so a
    /// single odd reading cannot poison the rest of the run.
    /// </summary>
    /// <param name="text">Text the provider saw.</param>
    /// <param name="actualTokens">Real prompt token count reported by the provider.</param>
    public void Calibrate(string text, int actualTokens)
    {
        var heuristic = _heuristic.Count(text);
        if (heuristic <= 0 || actualTokens <= 0) return;

        _factor = actualTokens / (double)heuristic;
    }

    /// <summary>Resets the correction factor to the pure heuristic, for a fresh run.</summary>
    public void Reset() => _factor = 1.0;
}
