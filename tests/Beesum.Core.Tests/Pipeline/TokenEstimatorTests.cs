using Beesum.Core.Tokens;
using Xunit;

namespace Beesum.Core.Tests.Pipeline;

public class TokenCounterTests
{
    [Fact]
    public void Heuristic_EmptyText_IsZero()
    {
        var counter = new HeuristicTokenCounter();

        Assert.Equal(0, counter.Count(string.Empty));
        Assert.Equal(0, counter.Count(null!));
    }

    [Fact]
    public void Heuristic_GrowsWithText()
    {
        var counter = new HeuristicTokenCounter();

        Assert.True(counter.Count("hello world") > 0);
        Assert.True(counter.Count(new string('x', 300)) > counter.Count("x"));
    }

    [Fact]
    public void Heuristic_MatchesLegacyFormula()
    {
        var counter = new HeuristicTokenCounter();

        Assert.Equal((5 + 2) / 3, counter.Count("hello"));
        Assert.Equal("heuristic", counter.Id);
    }

    [Fact]
    public void Calibrated_StartsWithHeuristicRatio()
    {
        var counter = new CalibratedTokenCounter();

        Assert.Equal((5 + 2) / 3, counter.Count("hello"));
        Assert.Equal(1.0, counter.CorrectionFactor);
        Assert.False(counter.NeedsRechunk);
        Assert.Equal("calibrated", counter.Id);
    }

    [Fact]
    public void Calibrated_CorrectsTheRatio()
    {
        var counter = new CalibratedTokenCounter();
        counter.Calibrate(new string('x', 24), 4);

        Assert.Equal(0.5, counter.CorrectionFactor);
        Assert.True(counter.NeedsRechunk);
    }

    [Fact]
    public void Calibrated_IgnoresDegenerateInputs()
    {
        var counter = new CalibratedTokenCounter();

        counter.Calibrate(string.Empty, 100);
        Assert.Equal(1.0, counter.CorrectionFactor);

        counter.Calibrate("text", 0);
        Assert.Equal(1.0, counter.CorrectionFactor);
    }

    [Fact]
    public void Calibrated_Reset_RestoresHeuristicRatio()
    {
        var counter = new CalibratedTokenCounter();
        counter.Calibrate(new string('x', 24), 4);
        counter.Reset();

        Assert.Equal(1.0, counter.CorrectionFactor);
        Assert.False(counter.NeedsRechunk);
    }
}
