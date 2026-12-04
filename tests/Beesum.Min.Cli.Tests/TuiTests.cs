using System.Text;
using Beesum.Core.Models;
using Spectre.Console;
using Xunit;

namespace Beesum.Min.Cli.Tests;

public class TuiTests
{
    private static (IAnsiConsole Console, StringWriter Writer) CreateConsole(int width = 120)
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new FixedWidthOutput(writer, width),
            Interactive = InteractionSupport.No,
        });

        return (console, writer);
    }

    [Fact]
    public void RenderResult_NarrowTerminal_UsesCompactLine()
    {
        var (console, writer) = CreateConsole(width: 40);
        var result = new SummaryResult(true, "Summary", "ollama")
        {
            Stats = new TranscriptStats(1000, 10, 250, 3),
        };

        Tui.RenderResult(console, result);

        var text = writer.ToString();
        Assert.Contains("Saved 75.0%", text, StringComparison.Ordinal);
        Assert.Contains("chars", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Token savings", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderResult_Success_ShowsProviderAndStats()
    {
        var (console, writer) = CreateConsole();
        var result = new SummaryResult(true, "Summary", "ollama", ModelName: "llama3.2")
        {
            Stats = new TranscriptStats(1000, 10, 250, 3),
        };

        Tui.RenderResult(console, result);

        var text = writer.ToString();
        Assert.Contains("ollama", text, StringComparison.Ordinal);
        Assert.Contains("llama3.2", text, StringComparison.Ordinal);
        Assert.Contains("Token savings", text, StringComparison.Ordinal);
        Assert.Contains("75.0", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderResult_Failure_ShowsErrorPanel()
    {
        var (console, writer) = CreateConsole();
        var result = new SummaryResult(false, string.Empty, "ollama", "model not pulled");

        Tui.RenderResult(console, result);

        Assert.Contains("model not pulled", writer.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void RenderResult_Truncated_ShowsWarning()
    {
        var (console, writer) = CreateConsole();
        var result = new SummaryResult(true, "Cut off", "ollama") { Truncated = true };

        Tui.RenderResult(console, result);

        Assert.Contains("--max-tokens", writer.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Console output with a fixed width, so narrow-terminal rendering is testable.</summary>
    private sealed class FixedWidthOutput : IAnsiConsoleOutput
    {
        public FixedWidthOutput(TextWriter writer, int width)
        {
            Writer = writer;
            Width = width;
        }

        public TextWriter Writer { get; }

        public bool IsTerminal => false;

        public int Width { get; }

        public int Height => 40;

        public void SetEncoding(Encoding encoding) { }
    }
}
