using System.Globalization;
using System.Text;
using Beesum.Core.Models;
using Spectre.Console;

namespace Beesum.Min.Cli;

/// <summary>
/// Optional terminal UI for interactive runs. Everything is rendered to stderr so
/// stdout stays exactly the summary (pipes, <c>--json</c> and redirection keep working).
/// </summary>
internal static class Tui
{
    /// <summary>Whether the pretty UI should be used for this invocation.</summary>
    public static bool IsEnabled(CliOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return !options.Json &&
               !options.Stdin &&
               options.BatchFile is null &&
               !Console.IsOutputRedirected &&
               !Console.IsErrorRedirected &&
               Environment.GetEnvironmentVariable("BEESUM_NO_TUI") is null;
    }

    /// <summary>Builds a Spectre console that writes to stderr.</summary>
    public static IAnsiConsole CreateConsole()
    {
        TryEnableUtf8();

        return AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Detect,
            ColorSystem = ColorSystemSupport.Detect,
            Out = new AnsiConsoleOutput(Console.Error),
            Interactive = InteractionSupport.Detect,
        });
    }

    /// <summary>
    /// Windows consoles often use an OEM code page (for example 866), which garbles the
    /// box-drawing characters. UTF-8 is safe in Windows Terminal and modern conhost.
    /// </summary>
    private static void TryEnableUtf8()
    {
        if (Console.IsOutputRedirected) return;

        try
        {
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException) { /* the console host does not allow changing it */ }
        catch (System.Security.SecurityException) { /* restricted host */ }
    }

    /// <summary>Runs the pipeline under a spinner, reporting pipeline stages live.</summary>
    public static async Task<SummaryResult> RunAsync(
        IAnsiConsole console,
        string target,
        Func<IProgress<PipelineStage>, Task<SummaryResult>> run)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(run);

        WriteHeader(console, target);
        var progress = new StatusProgress();
        SummaryResult? result = null;

        await console.Status()
            .StartAsync("Preparing...", async context =>
            {
                context.Spinner(Spinner.Known.Dots);
                context.SpinnerStyle(Style.Parse("yellow"));
                progress.Bind(context);
                result = await run(progress).ConfigureAwait(false);
            })
            .ConfigureAwait(false);

        return result ?? throw new InvalidOperationException("The pipeline returned no result.");
    }

    /// <summary>Draws the final status panel and the token-savings table.</summary>
    public static void RenderResult(IAnsiConsole console, SummaryResult result)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(result);

        if (!result.IsSuccess)
        {
            console.Write(new Panel(new Markup(Markup.Escape(result.ErrorMessage ?? "Unknown error")))
                .Header("[bold red]Failed[/]")
                .Border(BoxBorder.Rounded)
                .BorderStyle(Style.Parse("red")));
            return;
        }

        if (result.CacheHits > 0)
        {
            var source = result.CacheSource ?? "cache";
            console.MarkupLine("[grey]Cache hit ({0})[/]", Markup.Escape(source));
        }

        var details = new Grid();
        details.AddColumn(new GridColumn { NoWrap = true });
        details.AddColumn();
        AddDetail(details, "Provider", result.ProviderId ?? "unknown");
        if (!string.IsNullOrWhiteSpace(result.ModelName))
            AddDetail(details, "Model", result.ModelName);
        if (result.Duration is { } duration)
            AddDetail(details, "Time", duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
        if (result.Usage is { } usage)
            AddDetail(details, "Tokens", $"{usage.PromptTokens:N0} in / {usage.CompletionTokens:N0} out");

        console.Write(new Panel(details)
            .Header("[bold green]Ready[/]")
            .Border(BoxBorder.Rounded)
            .BorderStyle(Style.Parse("green")));

        if (result.Truncated)
        {
            console.MarkupLine(
                "[yellow]Warning:[/] the model may have been cut off. Raise [bold]--max-tokens[/] " +
                "(or [bold]BEESUM_OLLAMA_NUM_CTX[/] for Ollama).");
        }

        if (result.Stats is { } stats)
            WriteStats(console, stats);
    }

    private static void WriteHeader(IAnsiConsole console, string target)
    {
        console.Write(new Rule("[bold cyan]beesum-min[/]").LeftJustified());
        if (!string.IsNullOrWhiteSpace(target))
            console.MarkupLine("[grey]Source:[/] [deepskyblue1]{0}[/]", Markup.Escape(target));
        console.WriteLine();
    }

    private static void AddDetail(Grid grid, string label, string value) =>
        grid.AddRow($"[grey]{label}[/]", $"[white]{Markup.Escape(value)}[/]");

    private static void WriteStats(IAnsiConsole console, TranscriptStats stats)
    {
        var percent = stats.SavedPercent.ToString("0.0", CultureInfo.InvariantCulture);

        // A four-column table does not fit narrow terminals; use one readable line instead.
        if (console.Profile.Width < 60)
        {
            console.MarkupLine(
                "[bold green]Saved {0}%[/]: {1} -> {2} chars, ~{3} -> {4} tokens.",
                percent,
                stats.RawCharacters.ToString("N0", CultureInfo.InvariantCulture),
                stats.CleanCharacters.ToString("N0", CultureInfo.InvariantCulture),
                stats.EstimatedRawTokens.ToString("N0", CultureInfo.InvariantCulture),
                stats.EstimatedCleanTokens.ToString("N0", CultureInfo.InvariantCulture));
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderStyle(Style.Parse("cyan1"))
            .Title("[bold magenta]Token savings[/]");

        table.AddColumn(new TableColumn("[bold cyan]Text[/]") { NoWrap = true });
        table.AddColumn(new TableColumn("[bold cyan]Lines[/]") { Alignment = Justify.Right, NoWrap = true });
        table.AddColumn(new TableColumn("[bold cyan]Chars[/]") { Alignment = Justify.Right, NoWrap = true });
        table.AddColumn(new TableColumn("[bold cyan]~Tokens[/]") { Alignment = Justify.Right, NoWrap = true });

        table.AddRow(
            "[red]Raw .vtt[/]",
            stats.RawLines.ToString("N0", CultureInfo.InvariantCulture),
            stats.RawCharacters.ToString("N0", CultureInfo.InvariantCulture),
            stats.EstimatedRawTokens.ToString("N0", CultureInfo.InvariantCulture));
        table.AddRow(
            "[green]Cleaned[/]",
            stats.CleanLines.ToString("N0", CultureInfo.InvariantCulture),
            stats.CleanCharacters.ToString("N0", CultureInfo.InvariantCulture),
            stats.EstimatedCleanTokens.ToString("N0", CultureInfo.InvariantCulture));

        console.Write(table);
        console.MarkupLine(
            "[bold green]Saved {0}%[/] of the raw text (about [bold]{1}[/] tokens less) before the model saw it.",
            percent,
            (stats.EstimatedRawTokens - stats.EstimatedCleanTokens).ToString("N0", CultureInfo.InvariantCulture));
    }

    /// <summary>Bridges <see cref="IProgress{T}"/> stages to a Spectre status spinner.</summary>
    private sealed class StatusProgress : IProgress<PipelineStage>
    {
        private StatusContext? _context;

        public void Bind(StatusContext context) => _context = context;

        public void Report(PipelineStage value)
        {
            if (_context is null) return;

            _context.Status(Describe(value));
            _context.Refresh();
        }

        private static string Describe(PipelineStage stage) => stage switch
        {
            PipelineStage.Starting => "[grey]Preparing...[/]",
            PipelineStage.Downloading => "[deepskyblue1]Downloading subtitles with yt-dlp...[/]",
            PipelineStage.Parsing => "[blue]Cleaning and deduplicating WebVTT...[/]",
            PipelineStage.Chunking => "[magenta]Summarizing the transcript in chunks...[/]",
            PipelineStage.Summarizing => "[yellow]Asking the model...[/]",
            PipelineStage.Completed => "[green]Done[/]",
            _ => stage.ToString(),
        };
    }
}
