using Beesum.Core.Abstractions;
using Beesum.Core.Llm;
using Beesum.Core.Models;
using Beesum.Core.Parsing;
using Beesum.Core.Pipeline;
using Beesum.Testing;
using Xunit;

namespace Beesum.Core.Tests.Pipeline;

public class SummarizerPipelineTests
{
    private const string Url = "https://youtube.com/watch?v=abc";

    private static SummarizeCommand Command(string? localVtt = null) =>
        new(Url, PromptStyle.Neutral, OutputFormat.PlainText, localVtt);

    private static InMemorySubtitleParser Parser() => new()
    {
        ParseResult = new Transcript("abc", "en", new[]
        {
            new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Hi"),
        }),
    };

    private static string WriteTempVtt(string name = "abc.en.vtt")
    {
        var dir = Path.Combine(Path.GetTempPath(), "beesum-pipe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, "WEBVTT\n\n00:00:00.000 --> 00:00:01.000\nHi\n");
        return path;
    }

    [Fact]
    public async Task RunAsync_NoLocalVtt_DownloadsAndParsesAndSummarizes()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var ytDlp = new InMemoryYtDlpService
            {
                DownloadResult = new(true, tempVtt, "en"),
            };
            var parser = new InMemorySubtitleParser
            {
                ParseResult = new Transcript("abc", "en", new[]
                {
                    new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Hi"),
                }),
            };
            var provider = new InMemoryLlmProvider();
            var pipeline = new SummarizerPipeline(ytDlp, parser, new[] { provider });

            var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Single(ytDlp.DownloadCalls);
            Assert.Single(parser.ParseFileCalls);
            Assert.Equal("abc", parser.ParseFileCalls[0].SourceId);
            Assert.Equal(1, provider.SummarizeCallCount);
            Assert.NotNull(result.Duration);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_LocalVttProvided_SkipsDownload()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var ytDlp = new InMemoryYtDlpService();
            var parser = Parser();
            var provider = new InMemoryLlmProvider();
            var pipeline = new SummarizerPipeline(ytDlp, parser, new[] { provider });

            var result = await pipeline.RunAsync(Command(localVtt: tempVtt), cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Empty(ytDlp.DownloadCalls);
            Assert.Single(parser.ParseFileCalls);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_LocalVtt_ReportsTranscriptStats()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService(),
                Parser(),
                new[] { new InMemoryLlmProvider() });

            var result = await pipeline.RunAsync(
                Command(localVtt: tempVtt),
                cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.Stats);
            Assert.True(result.Stats!.RawCharacters > result.Stats.CleanCharacters);
            Assert.Equal(2, result.Stats.CleanCharacters);
            Assert.True(result.Stats.EstimatedRawTokens >= result.Stats.EstimatedCleanTokens);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_LocalVttDoesNotExist_ReturnsFailure()
    {
        var ytDlp = new InMemoryYtDlpService();
        var pipeline = new SummarizerPipeline(
            ytDlp,
            Parser(),
            new[] { new InMemoryLlmProvider() });

        var result = await pipeline.RunAsync(
            Command(localVtt: "/nonexistent/file.vtt"),
            cancellationToken: CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("not found", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(ytDlp.DownloadCalls);
    }

    [Fact]
    public async Task RunAsync_DownloadFailure_ReturnsFailureWithoutParsing()
    {
        var ytDlp = new InMemoryYtDlpService
        {
            DownloadResult = new(false, ErrorMessage: "video unavailable"),
        };
        var parser = Parser();
        var pipeline = new SummarizerPipeline(ytDlp, parser, new[] { new InMemoryLlmProvider() });

        var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("video unavailable", result.ErrorMessage);
        Assert.Empty(parser.ParseFileCalls);
    }

    [Fact]
    public async Task RunAsync_UnknownProvider_ReturnsFailureWithoutDownloading()
    {
        var ytDlp = new InMemoryYtDlpService();
        var pipeline = new SummarizerPipeline(
            ytDlp,
            Parser(),
            new[] { new InMemoryLlmProvider("other") },
            providerId: "missing");

        var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("missing", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(ytDlp.DownloadCalls);
    }

    [Fact]
    public async Task RunAsync_ReportsStagesInOrder()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var stages = new List<PipelineStage>();
            var progress = new InlineProgress(stages);
            var ytDlp = new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") };
            var pipeline = new SummarizerPipeline(
                ytDlp,
                Parser(),
                new[] { new InMemoryLlmProvider() });

            await pipeline.RunAsync(Command(), progress, CancellationToken.None);

            Assert.Equal(
                new[]
                {
                    PipelineStage.Starting,
                    PipelineStage.Downloading,
                    PipelineStage.Parsing,
                    PipelineStage.Summarizing,
                    PipelineStage.Completed,
                },
                stages);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_SummarizeFailure_DoesNotReportCompleted()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var stages = new List<PipelineStage>();
            var progress = new InlineProgress(stages);
            var ytDlp = new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") };
            var provider = new InMemoryLlmProvider
            {
                Result = new SummaryResult(false, string.Empty, "fake", "llm down"),
            };
            var pipeline = new SummarizerPipeline(ytDlp, Parser(), new[] { provider });

            var result = await pipeline.RunAsync(Command(), progress, CancellationToken.None);

            Assert.False(result.IsSuccess);
            Assert.DoesNotContain(PipelineStage.Completed, stages);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_CallerCancellation_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var pipeline = new SummarizerPipeline(
            new InMemoryYtDlpService(),
            Parser(),
            new[] { new InMemoryLlmProvider() });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => pipeline.RunAsync(Command(), cancellationToken: cts.Token));
    }

    [Fact]
    public async Task RunAsync_ConfiguredSubtitlesDirectoryNotWritable_FallsBackToWritableDirectory()
    {
        var tempVtt = WriteTempVtt();
        var blocked = Path.Combine(
            Path.GetTempPath(), "beesum-blocked-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocked, "a file, not a directory");
        try
        {
            var ytDlp = new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") };
            var pipeline = new SummarizerPipeline(
                ytDlp,
                Parser(),
                new[] { new InMemoryLlmProvider() },
                subtitlesDirectory: blocked);

            var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            var workDir = Assert.Single(ytDlp.DownloadCalls).OutputDirectory;
            Assert.NotEqual(blocked, workDir);
            Assert.False(Directory.Exists(workDir)); // fallback directory is temporary
        }
        finally
        {
            File.Delete(blocked);
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_ConfiguredSubtitlesDirectoryWritable_IsUsedAsStagingRoot()
    {
        var tempVtt = WriteTempVtt();
        var cacheDir = Path.Combine(
            Path.GetTempPath(), "beesum-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cacheDir);
        try
        {
            var ytDlp = new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") };
            var pipeline = new SummarizerPipeline(
                ytDlp,
                Parser(),
                new[] { new InMemoryLlmProvider() },
                subtitlesDirectory: cacheDir);

            var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            var workDir = Assert.Single(ytDlp.DownloadCalls).OutputDirectory;
            Assert.StartsWith(cacheDir, workDir, StringComparison.Ordinal);
            Assert.False(Directory.Exists(workDir)); // per-call staging directory is cleaned up
            Assert.True(Directory.Exists(cacheDir));
        }
        finally
        {
            Directory.Delete(cacheDir, recursive: true);
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_ConcurrentCalls_UseSeparateStagingDirectories()
    {
        var tempVtt = WriteTempVtt();
        var cacheDir = Path.Combine(
            Path.GetTempPath(), "beesum-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cacheDir);
        try
        {
            var firstYtDlp = new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") };
            var secondYtDlp = new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") };
            var first = new SummarizerPipeline(
                firstYtDlp, Parser(), new[] { new InMemoryLlmProvider() }, subtitlesDirectory: cacheDir);
            var second = new SummarizerPipeline(
                secondYtDlp, Parser(), new[] { new InMemoryLlmProvider() }, subtitlesDirectory: cacheDir);

            await Task.WhenAll(
                first.RunAsync(Command(), cancellationToken: CancellationToken.None),
                second.RunAsync(Command(), cancellationToken: CancellationToken.None));

            var firstDir = Assert.Single(firstYtDlp.DownloadCalls).OutputDirectory;
            var secondDir = Assert.Single(secondYtDlp.DownloadCalls).OutputDirectory;
            Assert.NotEqual(firstDir, secondDir);
            Assert.False(Directory.Exists(firstDir));
            Assert.False(Directory.Exists(secondDir));
        }
        finally
        {
            Directory.Delete(cacheDir, recursive: true);
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_DottedVideoId_KeepsEverythingBeforeLanguageSuffix()
    {
        var tempVtt = WriteTempVtt("my.video.en.vtt");
        try
        {
            var parser = Parser();
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") },
                parser,
                new[] { new InMemoryLlmProvider() });

            await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            var parsed = Assert.Single(parser.ParseFileCalls);
            Assert.Equal("my.video", parsed.SourceId);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_Success_ExposesSubtitleLanguage()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "ru") },
                new InMemorySubtitleParser
                {
                    ParseResult = new Transcript("abc", "ru", new[]
                    {
                        new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Hi"),
                    }),
                },
                new[] { new InMemoryLlmProvider() });

            var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal("ru", result.Language);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_ForwardsPromptOverrides()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var provider = new InMemoryLlmProvider();
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") },
                Parser(),
                new[] { provider });

            var command = new SummarizeCommand(
                Url,
                PromptStyle.Neutral,
                OutputFormat.PlainText,
                Instructions: "five bullets",
                SystemPrompt: "You are terse.");

            await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

            var request = Assert.Single(provider.Requests);
            Assert.Equal("five bullets", request.Instructions);
            Assert.Equal("You are terse.", request.SystemPrompt);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }
    [Fact]
    public async Task RunAsync_PreParsedTranscript_SkipsDownloadAndParsing()
    {
        var ytDlp = new InMemoryYtDlpService();
        var parser = Parser();
        var provider = new InMemoryLlmProvider();
        var pipeline = new SummarizerPipeline(ytDlp, parser, new[] { provider });

        var transcript = new Transcript("abc", "en", new[]
        {
            new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Hi"),
        });

        var result = await pipeline.RunAsync(
            new SummarizeCommand(
                Url: string.Empty,
                PromptStyle.Neutral,
                OutputFormat.PlainText,
                Transcript: transcript),
            cancellationToken: CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(ytDlp.DownloadCalls);
        Assert.Empty(parser.ParseFileCalls);
        Assert.Single(provider.Requests);
    }
    [Fact]
    public async Task RunAsync_LongTranscript_SplitsAndCombines()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var parser = new InMemorySubtitleParser { ParseResult = LongTranscript() };
            var provider = new InMemoryLlmProvider();
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") },
                parser,
                new[] { provider },
                chunkTokens: 20);

            var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.True(provider.SummarizeCallCount > 2);
            Assert.Contains("part 1 of", provider.Requests[0].Instructions, StringComparison.Ordinal);
            Assert.Contains("partial summaries", provider.Requests[^1].Instructions, StringComparison.Ordinal);
            Assert.NotNull(result.Duration);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_LongTranscript_SumsUsage()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var provider = new InMemoryLlmProvider();
            for (var i = 0; i < 20; i++)
                provider.Enqueue(new SummaryResult(true, $"partial {i}", "in-memory", Usage: new TokenUsage(1, 1, 2)));

            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") },
                new InMemorySubtitleParser { ParseResult = LongTranscript() },
                new[] { provider },
                chunkTokens: 20);

            var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.Usage);
            Assert.Equal(provider.SummarizeCallCount * 2, result.Usage.TotalTokens);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_ChunkFailure_ReturnsChunkError()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var provider = new InMemoryLlmProvider()
                .Enqueue(new SummaryResult(true, "ok", "in-memory"))
                .Enqueue(new SummaryResult(false, string.Empty, "in-memory", "boom"));

            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") },
                new InMemorySubtitleParser { ParseResult = LongTranscript() },
                new[] { provider },
                chunkTokens: 20);

            var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.False(result.IsSuccess);
            Assert.Contains("Chunk 2/", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("boom", result.ErrorMessage, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_ChunkingDisabled_KeepsOneCall()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var provider = new InMemoryLlmProvider();
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") },
                new InMemorySubtitleParser { ParseResult = LongTranscript() },
                new[] { provider },
                chunkingEnabled: false,
                chunkTokens: 20);

            var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(1, provider.SummarizeCallCount);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }
    [Fact]
    public async Task RunAsync_EmptyTranscript_ReturnsFailure()
    {
        var provider = new InMemoryLlmProvider();
        var pipeline = new SummarizerPipeline(
            new InMemoryYtDlpService(),
            Parser(),
            new[] { provider });

        var command = new SummarizeCommand(
            Url: string.Empty,
            PromptStyle.Neutral,
            OutputFormat.PlainText,
            Transcript: new Transcript("abc", "en", Array.Empty<SubtitleSegment>()));

        var result = await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("No subtitle text", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(0, provider.SummarizeCallCount);
    }
    [Fact]
    public async Task RunAsync_Timestamps_ForwardsToProvider()
    {
        var provider = new InMemoryLlmProvider();
        var pipeline = new SummarizerPipeline(
            new InMemoryYtDlpService(),
            Parser(),
            new[] { provider });

        var command = new SummarizeCommand(
            Url: string.Empty,
            PromptStyle.Neutral,
            OutputFormat.PlainText,
            Transcript: new Transcript("abc", "en", new[]
            {
                new SubtitleSegment(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(7), "Hi"),
            }),
            Timestamps: true);

        var result = await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(provider.Requests);
        Assert.True(request.Timestamps);
        Assert.Equal("[00:00:05] Hi", request.Transcript.ToPlainText(timestamps: true));
    }
    [Fact]
    public async Task RunAsync_MindMap_NormalizesProviderOutline()
    {
        var provider = new InMemoryLlmProvider("in-memory")
        {
            Result = new SummaryResult(true, "- Caching\n  - Keys\n  - Invalidation", "in-memory"),
        };
        var pipeline = new SummarizerPipeline(
            new InMemoryYtDlpService(),
            Parser(),
            new[] { provider },
            providerId: "in-memory");

        var command = new SummarizeCommand(
            Url: string.Empty,
            PromptStyle.Neutral,
            OutputFormat.MindMap,
            Transcript: new Transcript("abc", "en", new[]
            {
                new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Hi"),
            }));

        var result = await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("```mermaid", result.Content, StringComparison.Ordinal);
        Assert.Contains("root((Caching))", result.Content, StringComparison.Ordinal);
    }
    [Fact]
    public async Task RunAsync_SaveVtt_CopiesTheDownloadedFile()
    {
        var tempVtt = WriteTempVtt();
        var target = Path.Combine(Path.GetTempPath(), "beesum-saved-" + Guid.NewGuid().ToString("N") + ".vtt");
        try
        {
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService(),
                Parser(),
                new[] { new InMemoryLlmProvider() });

            var command = new SummarizeCommand(
                Url,
                PromptStyle.Neutral,
                OutputFormat.PlainText,
                LocalVttPath: tempVtt,
                SaveVttPath: target);

            var result = await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.True(File.Exists(target));
            Assert.Equal(await File.ReadAllTextAsync(tempVtt), await File.ReadAllTextAsync(target));
        }
        finally
        {
            File.Delete(target);
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_FromTo_FiltersCues()
    {
        var provider = new InMemoryLlmProvider("transcript-only");
        var pipeline = new SummarizerPipeline(
            new InMemoryYtDlpService(),
            Parser(),
            new[] { provider });

        var command = new SummarizeCommand(
            Url: string.Empty,
            PromptStyle.Neutral,
            OutputFormat.PlainText,
            Transcript: new Transcript("abc", "en", new[]
            {
                new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(10), "first"),
                new SubtitleSegment(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(30), "second"),
            }),
            From: TimeSpan.FromSeconds(15),
            To: TimeSpan.FromSeconds(25));

        var result = await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(provider.Requests);
        Assert.Equal("second", request.Transcript.ToPlainText());
    }
    [Fact]
    public async Task RunAsync_SaveTranscript_WritesTheRawClippedText()
    {
        var target = Path.Combine(Path.GetTempPath(), "beesum-transcript-" + Guid.NewGuid().ToString("N") + ".md");
        try
        {
            var provider = new InMemoryLlmProvider
            {
                Result = new SummaryResult(true, "summary", "in-memory"),
            };
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService(),
                Parser(),
                new[] { provider });

            var command = new SummarizeCommand(
                Url: string.Empty,
                PromptStyle.Neutral,
                OutputFormat.PlainText,
                Transcript: new Transcript("abc", "en", new[]
                {
                    new SubtitleSegment(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(7), "Hi"),
                }),
                Timestamps: true,
                SaveTranscriptPath: target);

            var result = await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal("summary", result.Content);
            Assert.Equal("[00:00:05] Hi", await File.ReadAllTextAsync(target));
        }
        finally
        {
            File.Delete(target);
        }
    }
    [Fact]
    public async Task RunAsync_TranscriptOnlyProvider_ReturnsFullTextWithoutChunking()
    {
        var transcript = LongTranscript();
        var pipeline = new SummarizerPipeline(
            new InMemoryYtDlpService(),
            Parser(),
            new ILlmProvider[] { new TranscriptOnlyLlmProvider() },
            chunkTokens: 20);

        var command = new SummarizeCommand(
            Url: string.Empty,
            PromptStyle.Neutral,
            OutputFormat.PlainText,
            Transcript: transcript);

        var result = await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(transcript.ToPlainText(), result.Content);
    }

    [Fact]
    public async Task RunAsync_TruncatedChunk_MarksFinalResultTruncated()
    {
        var pipeline = new SummarizerPipeline(
            new InMemoryYtDlpService(),
            Parser(),
            new ILlmProvider[] { new TruncatingProvider() },
            providerId: TruncatingProvider.ProviderId,
            chunkTokens: 20);

        var command = new SummarizeCommand(
            Url: string.Empty,
            PromptStyle.Neutral,
            OutputFormat.PlainText,
            Transcript: LongTranscript());

        var result = await pipeline.RunAsync(command, cancellationToken: CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Truncated);
    }

    [Fact]
    public async Task RunAsync_CancelDuringDownload_Throws()
    {
        using var cts = new CancellationTokenSource();
        var download = new BlockingYtDlp();
        var pipeline = new SummarizerPipeline(
            download,
            Parser(),
            new[] { new InMemoryLlmProvider() });

        var run = pipeline.RunAsync(Command(), cancellationToken: cts.Token);
        await download.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    /// <summary>yt-dlp stand-in that blocks until the caller cancels.</summary>
    private sealed class BlockingYtDlp : IYtDlpService
    {
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<VideoInfo?> GetInfoAsync(string url, CancellationToken cancellationToken = default) =>
            Task.FromResult<VideoInfo?>(null);

        public Task<bool> CheckForUpdatesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<bool> UpdateAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public async Task<SubtitleDownloadResult> DownloadSubtitlesAsync(
            string url,
            string outputDirectory,
            CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }

        public Task<SubtitleDownloadResult> DownloadSubtitlesAsync(
            string url,
            string outputDirectory,
            IReadOnlyList<string>? languages,
            CancellationToken cancellationToken = default) =>
            DownloadSubtitlesAsync(url, outputDirectory, cancellationToken);

        public Task<SubtitleDownloadResult> DownloadAudioAsync(
            string url,
            string outputDirectory,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new SubtitleDownloadResult(false, ErrorMessage: "not configured"));
    }

    /// <summary>Reports the first reply as cut off and every later one as complete.</summary>
    private sealed class TruncatingProvider : ILlmProvider
    {
        public const string ProviderId = "truncating";

        private int _calls;

        public string Id => ProviderId;

        public string DisplayName => "Truncating (test)";

        public Task<LlmAvailability> ProbeAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LlmAvailability(true));

        public Task<SummaryResult> SummarizeAsync(
            SummaryRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new SummaryResult(true, "partial", Id)
            {
                Truncated = Interlocked.Increment(ref _calls) == 1,
            });
    }

    [Fact]
    public async Task RunAsync_TranscriptCacheHit_SkipsParsing()
    {
        var tempVtt = WriteTempVtt("abc.en.vtt");
        try
        {
            var cache = new InMemoryTranscriptCache();
            await cache.SetAsync(
                new Transcript("abc", "", new[]
                {
                    new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Cached"),
                }),
                VttParser.ParserVersion);

            var parser = Parser();
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService(),
                parser,
                new ILlmProvider[] { new TranscriptOnlyLlmProvider() },
                transcriptCache: cache);

            var result = await pipeline.RunAsync(
                Command(localVtt: tempVtt),
                cancellationToken: CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Empty(parser.ParseFileCalls);
            Assert.Equal("Cached", result.Content);
            Assert.Equal(1, result.CacheHits);
            Assert.Equal("transcript", result.CacheSource);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_SummaryCacheHit_OnSecondRun_SkipsProviderCall()
    {
        var tempVtt = WriteTempVtt();
        try
        {
            var provider = new InMemoryLlmProvider("fake")
            {
                Result = new SummaryResult(true, "summary", "fake"),
            };
            var summaryCache = new InMemorySummaryCache();
            var pipeline = new SummarizerPipeline(
                new InMemoryYtDlpService { DownloadResult = new(true, tempVtt, "en") },
                Parser(),
                new[] { provider },
                providerId: "fake",
                summaryCache: summaryCache);

            var first = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);
            var second = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

            Assert.True(first.IsSuccess);
            Assert.True(second.IsSuccess);
            Assert.Equal(1, provider.SummarizeCallCount);
            Assert.Equal(0, first.CacheHits);
            Assert.Equal(1, second.CacheHits);
            Assert.Equal("summary", second.CacheSource);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(tempVtt)!, true);
        }
    }

    [Fact]
    public async Task RunAsync_NoSubtitles_WhisperFallbackTranscribes()
    {
        var ytDlp = new InMemoryYtDlpService
        {
            DownloadResult = new(
                false,
                ErrorMessage: "No .vtt file was produced. No subtitles for 'en'; the video has no subtitles or automatic captions."),
            DownloadAudioResult = new(true, "abc.wav"),
        };
        var transcription = new InMemoryTranscriptionService
        {
            IsConfigured = true,
            TranscribeResult = new Transcript("abc", "en", new[]
            {
                new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Transcribed"),
            }),
        };
        var pipeline = new SummarizerPipeline(
            ytDlp,
            Parser(),
            new[] { new InMemoryLlmProvider() },
            transcriptionService: transcription);

        var result = await pipeline.RunAsync(Command(), cancellationToken: CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(ytDlp.DownloadAudioCalls);
        Assert.Single(transcription.TranscribeCalls);
        Assert.NotNull(result.Stats);
        Assert.Equal("whisper", result.Stats!.Source);
    }

    private static Transcript LongTranscript() =>
        new("abc", "en", Enumerable.Range(0, 12)
            .Select(i => new SubtitleSegment(
                TimeSpan.FromSeconds(i),
                TimeSpan.FromSeconds(i + 1),
                "alpha beta gamma delta"))
            .ToArray());
    /// <summary>
    /// Synchronous <see cref="IProgress{T}"/>: <see cref="Progress{T}"/> posts to the
    /// thread pool and reorders callbacks, which makes stage-order assertions flaky.
    /// </summary>
    private sealed class InlineProgress : IProgress<PipelineStage>
    {
        private readonly List<PipelineStage> _stages;

        public InlineProgress(List<PipelineStage> stages) => _stages = stages;

        public void Report(PipelineStage value) => _stages.Add(value);
    }
}
