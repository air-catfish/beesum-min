using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Beesum.Core.Abstractions;
using Beesum.Core.Llm;
using Beesum.Core.Models;
using Beesum.Core.Parsing;
using Beesum.Core.Tokens;
using Beesum.Core.Transcription;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Beesum.Core.Pipeline;

/// <inheritdoc cref="ISummarizerPipeline" />
internal sealed class SummarizerPipeline : ISummarizerPipeline
{
    private const string TranscriptCacheSource = "transcript";
    private const string SummaryCacheSource = "summary";

    private readonly IYtDlpService _ytDlp;
    private readonly ISubtitleParser _parser;
    private readonly IReadOnlyList<ILlmProvider> _providers;
    private readonly string _providerId;
    private readonly string? _subtitlesDirectory;
    private readonly ILogger<SummarizerPipeline> _logger;
    private readonly bool _chunkingEnabled;
    private readonly int _chunkTokens;
    private readonly ITokenCounter _tokenCounter;
    private readonly ITranscriptCache? _transcriptCache;
    private readonly ISummaryCache? _summaryCache;
    private readonly ITranscriptionService _transcriptionService;
    private readonly bool _enableCache;
    private readonly bool _refreshCache;
    private readonly string? _modelId;
    private readonly TranscriptChunker _chunker;

    /// <summary>
    /// Creates a pipeline that downloads subtitles (unless a local <c>.vtt</c> is given),
    /// parses them, and summarizes the transcript with the provider registered under
    /// <paramref name="providerId"/>.
    /// </summary>
    /// <param name="ytDlp">Subtitle download service.</param>
    /// <param name="parser">WebVTT parser.</param>
    /// <param name="providers">Registered LLM providers.</param>
    /// <param name="providerId">Id of the provider to use (e.g. <c>transcript-only</c>, <c>ollama</c>).</param>
    /// <param name="subtitlesDirectory">Optional persistent directory for downloaded <c>.vtt</c> files; when <c>null</c>, a temp directory is used and cleaned up.</param>
    /// <param name="logger">Optional logger; <c>null</c> uses a no-op logger.</param>
    /// <param name="chunkingEnabled">Whether long transcripts are split into chunks.</param>
    /// <param name="chunkTokens">Approximate input budget per chunk.</param>
    /// <param name="tokenCounter">Token counter used for chunk sizing; <c>null</c> uses the heuristic.</param>
    /// <param name="transcriptCache">Transcript cache; <c>null</c> disables transcript caching.</param>
    /// <param name="summaryCache">Summary cache; <c>null</c> disables summary caching.</param>
    /// <param name="transcriptionService">Transcription fallback; <c>null</c> disables it.</param>
    /// <param name="enableCache">Whether caches are read and written.</param>
    /// <param name="refreshCache">Whether to ignore existing cache entries (results are still written).</param>
    /// <param name="modelId">Resolved model id, used in the summary cache key.</param>
    public SummarizerPipeline(
        IYtDlpService ytDlp,
        ISubtitleParser parser,
        IEnumerable<ILlmProvider> providers,
        string providerId = "transcript-only",
        string? subtitlesDirectory = null,
        ILogger<SummarizerPipeline>? logger = null,
        bool chunkingEnabled = true,
        int chunkTokens = 6000,
        ITokenCounter? tokenCounter = null,
        ITranscriptCache? transcriptCache = null,
        ISummaryCache? summaryCache = null,
        ITranscriptionService? transcriptionService = null,
        bool enableCache = true,
        bool refreshCache = false,
        string? modelId = null)
    {
        ArgumentNullException.ThrowIfNull(ytDlp);
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);

        _ytDlp = ytDlp;
        _parser = parser;
        _providers = providers.ToList();
        _providerId = providerId;
        _subtitlesDirectory = subtitlesDirectory;
        _logger = logger ?? NullLogger<SummarizerPipeline>.Instance;
        _chunkingEnabled = chunkingEnabled;
        _chunkTokens = chunkTokens;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_chunkTokens, nameof(chunkTokens));
        _tokenCounter = tokenCounter ?? new HeuristicTokenCounter();
        _transcriptCache = transcriptCache;
        _summaryCache = summaryCache;
        _transcriptionService = transcriptionService ?? new NullTranscriptionService();
        _enableCache = enableCache;
        _refreshCache = refreshCache;
        _modelId = modelId;
        _chunker = new TranscriptChunker(_tokenCounter);
    }

    /// <inheritdoc />
    public async Task<SummaryResult> RunAsync(
        SummarizeCommand command,
        IProgress<PipelineStage>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        progress?.Report(PipelineStage.Starting);
        _logger.LogDebug("Pipeline started with provider {ProviderId}.", _providerId);

        var provider = _providers.FirstOrDefault(p =>
            string.Equals(p.Id, _providerId, StringComparison.Ordinal));
        if (provider is null)
        {
            _logger.LogWarning("LLM provider {ProviderId} is not registered.", _providerId);
            return new SummaryResult(
                false,
                string.Empty,
                _providerId,
                $"LLM provider '{_providerId}' is not registered.");
        }

        if (command.From is not null && command.To is not null && command.From.Value >= command.To.Value)
        {
            return new SummaryResult(
                false,
                string.Empty,
                provider.Id,
                "'from' must be before 'to'.");
        }

        ResetCalibration();

        if (command.Transcript is not null)
        {
            var clipped = command.Transcript.Slice(command.From, command.To);
            if ((command.From is not null || command.To is not null) && clipped.Segments.Count == 0)
            {
                return new SummaryResult(
                    false,
                    string.Empty,
                    provider.Id,
                    "No cues in the selected time range.");
            }

            var transcriptSaveError = TrySaveTranscript(
                clipped,
                command.SaveTranscriptPath,
                command.Timestamps);
            if (transcriptSaveError is not null)
            {
                return new SummaryResult(false, string.Empty, provider.Id, transcriptSaveError);
            }

            return await SummarizeAsync(
                provider,
                clipped,
                command,
                progress,
                cancellationToken,
                stats: null,
                cacheHits: 0,
                cacheSource: null).ConfigureAwait(false);
        }

        var createdTempDir = false;
        string? tempDir = null;

        try
        {
            int cacheHits = 0;
            string? cacheSource = null;

            if (!string.IsNullOrWhiteSpace(command.LocalVttPath))
            {
                if (!File.Exists(command.LocalVttPath))
                {
                    return new SummaryResult(
                        false,
                        string.Empty,
                        null,
                        $"Local .vtt not found: {command.LocalVttPath}");
                }

                var sourceId = DeriveSourceId(command.LocalVttPath);
                var loaded = await LoadTranscriptFromVttAsync(
                    command.LocalVttPath,
                    sourceId,
                    language: null,
                    progress,
                    cancellationToken).ConfigureAwait(false);
                cacheHits += loaded.CacheHits;
                cacheSource ??= loaded.CacheSource;

                return await FinishAsync(
                    provider,
                    loaded.Transcript,
                    command,
                    progress,
                    cancellationToken,
                    rawText: loaded.RawText,
                    vttPath: command.LocalVttPath,
                    sourceKind: "captions",
                    cacheHits,
                    cacheSource).ConfigureAwait(false);
            }

            if (string.IsNullOrWhiteSpace(command.Url))
            {
                return new SummaryResult(
                    false,
                    string.Empty,
                    null,
                    "URL is required when no local .vtt is provided.");
            }

            progress?.Report(PipelineStage.Downloading);

            string workDir;
            try
            {
                var work = CreateWorkDirectory();
                workDir = work.Path;
                tempDir = work.IsTemporary ? work.Path : null;
                createdTempDir = work.IsTemporary;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new SummaryResult(
                    false,
                    string.Empty,
                    null,
                    "Cannot create a working directory for subtitles. " +
                    "Check that %TEMP% is writable (antivirus or group policy can block it) " +
                    $"and try again. Details: {ex.Message}");
            }

            var download = await _ytDlp
                .DownloadSubtitlesAsync(command.Url, workDir, command.SubtitleLanguages, cancellationToken)
                .ConfigureAwait(false);

            if (!download.IsSuccess || string.IsNullOrEmpty(download.FilePath))
            {
                if (_transcriptionService.IsConfigured && IsNoSubtitlesFailure(download.ErrorMessage))
                {
                    return await TranscribeFallbackAsync(
                        provider,
                        command,
                        workDir,
                        progress,
                        cancellationToken).ConfigureAwait(false);
                }

                return new SummaryResult(
                    false,
                    string.Empty,
                    null,
                    download.ErrorMessage ?? "Subtitle download failed.");
            }

            var vttPath = download.FilePath;
            var language = download.Language;
            var downloadSourceId = DeriveSourceId(vttPath);

            var downloaded = await LoadTranscriptFromVttAsync(
                vttPath,
                downloadSourceId,
                language,
                progress,
                cancellationToken).ConfigureAwait(false);
            cacheHits += downloaded.CacheHits;
            cacheSource ??= downloaded.CacheSource;

            return await FinishAsync(
                provider,
                downloaded.Transcript,
                command,
                progress,
                cancellationToken,
                rawText: downloaded.RawText,
                vttPath,
                sourceKind: "captions",
                cacheHits,
                cacheSource).ConfigureAwait(false);
        }
        finally
        {
            if (createdTempDir && tempDir is not null)
            {
                try
                {
                    Directory.Delete(tempDir, recursive: true);
                }
                catch (IOException) { /* best effort */ }
                catch (UnauthorizedAccessException) { /* best effort */ }
            }
        }
    }

    private async Task<SummaryResult> TranscribeFallbackAsync(
        ILlmProvider provider,
        SummarizeCommand command,
        string workDir,
        IProgress<PipelineStage>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(PipelineStage.Downloading);
        var audio = await _ytDlp
            .DownloadAudioAsync(command.Url, workDir, cancellationToken)
            .ConfigureAwait(false);

        if (!audio.IsSuccess || string.IsNullOrEmpty(audio.FilePath))
        {
            return new SummaryResult(
                false,
                string.Empty,
                null,
                audio.ErrorMessage ?? "Audio download failed.");
        }

        Transcript transcript;
        try
        {
            progress?.Report(PipelineStage.Parsing);
            transcript = await _transcriptionService
                .TranscribeAsync(audio.FilePath, null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Whisper transcription failed.");
            return new SummaryResult(
                false,
                string.Empty,
                null,
                $"Whisper transcription failed: {ex.Message}");
        }

        await TrySetTranscriptAsync(transcript, cancellationToken).ConfigureAwait(false);

        return await FinishAsync(
            provider,
            transcript,
            command,
            progress,
            cancellationToken,
            rawText: null,
            vttPath: null,
            sourceKind: "whisper",
            cacheHits: 0,
            cacheSource: null).ConfigureAwait(false);
    }

    private async Task<SummaryResult> FinishAsync(
        ILlmProvider provider,
        Transcript transcript,
        SummarizeCommand command,
        IProgress<PipelineStage>? progress,
        CancellationToken cancellationToken,
        string? rawText,
        string? vttPath,
        string sourceKind,
        int cacheHits,
        string? cacheSource)
    {
        if (vttPath is not null && !string.IsNullOrWhiteSpace(command.SaveVttPath))
        {
            var saveError = TrySaveVtt(vttPath, command.SaveVttPath);
            if (saveError is not null)
            {
                return new SummaryResult(false, string.Empty, provider.Id, saveError);
            }
        }

        var stats = ComputeStats(rawText, transcript, sourceKind, _tokenCounter.Id);

        var clipped = transcript.Slice(command.From, command.To);
        if ((command.From is not null || command.To is not null) && clipped.Segments.Count == 0)
        {
            return new SummaryResult(
                false,
                string.Empty,
                provider.Id,
                "No cues in the selected time range.");
        }

        var transcriptSaveError = TrySaveTranscript(
            clipped,
            command.SaveTranscriptPath,
            command.Timestamps);
        if (transcriptSaveError is not null)
        {
            return new SummaryResult(false, string.Empty, provider.Id, transcriptSaveError);
        }

        return await SummarizeAsync(
            provider,
            clipped,
            command,
            progress,
            cancellationToken,
            stats,
            cacheHits,
            cacheSource).ConfigureAwait(false);
    }

    private async Task<SummaryResult> SummarizeAsync(
        ILlmProvider provider,
        Transcript transcript,
        SummarizeCommand command,
        IProgress<PipelineStage>? progress,
        CancellationToken cancellationToken,
        TranscriptStats? stats = null,
        int cacheHits = 0,
        string? cacheSource = null)
    {
        if (transcript.Segments.Count == 0 || string.IsNullOrWhiteSpace(transcript.ToPlainText()))
        {
            return new SummaryResult(
                false,
                string.Empty,
                provider.Id,
                "No subtitle text found.",
                Language: NullIfEmpty(transcript.Language))
            {
                CacheHits = cacheHits,
                CacheSource = cacheSource,
            };
        }

        var isTranscriptOnly = provider is TranscriptOnlyLlmProvider;
        var summaryKey = !_enableCache || isTranscriptOnly
            ? null
            : ComputeSummaryCacheKey(transcript, command);

        if (summaryKey is not null && !_refreshCache)
        {
            var cached = await TryGetSummaryAsync(summaryKey, cancellationToken).ConfigureAwait(false);
            if (cached is not null)
            {
                _logger.LogDebug("Summary cache hit for provider {ProviderId}.", provider.Id);
                return AttachRunMetadata(
                    cached with
                    {
                        CacheHits = cacheHits + 1,
                        CacheSource = SummaryCacheSource,
                    },
                    stats,
                    transcript);
            }
        }

        var chunking = _chunkingEnabled && !command.NoChunk &&
                       !isTranscriptOnly &&
                       _tokenCounter.Count(transcript.ToPlainText()) > _chunkTokens;

        var (result, firstUsage) = chunking
            ? await SummarizeChunkedAsync(
                provider,
                transcript,
                command,
                progress,
                cancellationToken).ConfigureAwait(false)
            : await SummarizeSingleAsync(
                provider,
                transcript,
                command,
                progress,
                cancellationToken).ConfigureAwait(false);

        if (command.Format == OutputFormat.MindMap &&
            result.IsSuccess &&
            !string.Equals(provider.Id, "transcript-only", StringComparison.Ordinal))
        {
            result = result with { Content = Beesum.Core.Formatting.MindMapFormatter.Normalize(result.Content) };
        }

        if (!string.IsNullOrWhiteSpace(transcript.Language))
            result = result with { Language = transcript.Language };

        var withStats = stats is null ? result : result with { Stats = stats with { PromptTokensActual = firstUsage?.PromptTokens } };
        withStats = withStats with
        {
            CacheHits = cacheHits,
            CacheSource = cacheSource,
        };

        if (summaryKey is not null && withStats.IsSuccess)
            await TrySetSummaryAsync(summaryKey, withStats, cancellationToken).ConfigureAwait(false);

        return withStats;
    }

    private static SummaryResult AttachRunMetadata(
        SummaryResult result,
        TranscriptStats? stats,
        Transcript transcript)
    {
        if (!string.IsNullOrWhiteSpace(transcript.Language))
            result = result with { Language = transcript.Language };

        return stats is null ? result : result with { Stats = stats };
    }

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private async Task<(SummaryResult Result, TokenUsage? FirstUsage)> SummarizeChunkedAsync(
        ILlmProvider provider,
        Transcript transcript,
        SummarizeCommand command,
        IProgress<PipelineStage>? progress,
        CancellationToken cancellationToken)
    {
        var chunks = _chunker.Split(transcript, _chunkTokens);
        if (chunks.Count <= 1)
        {
            return await SummarizeSingleAsync(
                provider,
                transcript,
                command,
                progress,
                cancellationToken).ConfigureAwait(false);
        }

        progress?.Report(PipelineStage.Chunking);
        _logger.LogInformation("Transcript split into {ChunkCount} chunks.", chunks.Count);

        var stopwatch = Stopwatch.StartNew();
        var partials = new List<string>(chunks.Count);
        var usages = new List<TokenUsage>();
        string? modelName = null;
        var anyTruncated = false;
        TokenUsage? firstUsage = null;

        var firstRequest = MapRequest(chunks[0], 0, chunks.Count, command);
        var first = await provider.SummarizeAsync(firstRequest, cancellationToken).ConfigureAwait(false);
        if (!first.IsSuccess)
        {
            return (
                new SummaryResult(
                    false,
                    string.Empty,
                    first.ProviderId ?? _providerId,
                    $"Chunk 1/{chunks.Count} failed: {first.ErrorMessage}"),
                firstUsage);
        }

        firstUsage = first.Usage;
        partials.Add(first.Content);
        if (first.Usage is not null) usages.Add(first.Usage);
        modelName ??= first.ModelName;
        anyTruncated |= first.Truncated;

        CalibrateCounter(chunks[0].ToPlainText(command.Timestamps), firstUsage);

        if (NeedsRechunk())
        {
            chunks = RechunkAfterCalibration(chunks);
            _logger.LogInformation("Re-chunked the remaining transcript into {ChunkCount} chunks.", chunks.Count);
        }

        for (var index = 1; index < chunks.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogDebug("Summarizing chunk {Index}/{Count}.", index + 1, chunks.Count);

            var partial = await provider
                .SummarizeAsync(MapRequest(chunks[index], index, chunks.Count, command), cancellationToken)
                .ConfigureAwait(false);
            if (!partial.IsSuccess)
            {
                _logger.LogWarning(
                    "Chunk {Index}/{Count} failed: {ErrorMessage}",
                    index + 1,
                    chunks.Count,
                    partial.ErrorMessage);

                return (
                    new SummaryResult(
                        false,
                        string.Empty,
                        partial.ProviderId ?? _providerId,
                        $"Chunk {index + 1}/{chunks.Count} failed: {partial.ErrorMessage}"),
                    firstUsage);
            }

            partials.Add(partial.Content);
            if (partial.Usage is not null) usages.Add(partial.Usage);
            modelName ??= partial.ModelName;
            anyTruncated |= partial.Truncated;
        }

        var final = await ReduceAsync(
            provider,
            partials,
            command,
            transcript.SourceId,
            transcript.Language,
            usages,
            depth: 0,
            cancellationToken).ConfigureAwait(false);

        stopwatch.Stop();

        if (!final.IsSuccess)
            return (final, firstUsage);

        progress?.Report(PipelineStage.Completed);
        _logger.LogInformation(
            "Chunked summary completed with provider {ProviderId} in {ElapsedMs} ms.",
            final.ProviderId,
            stopwatch.ElapsedMilliseconds);

        return (
            final with
            {
                ModelName = final.ModelName ?? modelName,
                Usage = SumUsage(usages),
                Duration = stopwatch.Elapsed,
                Truncated = final.Truncated || anyTruncated,
            },
            firstUsage);
    }

    private static SummaryRequest MapRequest(
        Transcript chunk,
        int index,
        int count,
        SummarizeCommand command) =>
        new(
            chunk,
            command.Style,
            command.Format,
            $"This is part {index + 1} of {count} of a transcript. " +
            "Summarize only this part: keep names, numbers, decisions, and conclusions. " +
            "The partial summaries will be combined later.",
            command.SystemPrompt,
            command.Timestamps);

    private async Task<SummaryResult> ReduceAsync(
        ILlmProvider provider,
        IReadOnlyList<string> partials,
        SummarizeCommand command,
        string sourceId,
        string language,
        List<TokenUsage> usages,
        int depth,
        CancellationToken cancellationToken)
    {
        var combinedText = string.Join("\n\n", partials);

        if (depth < 3 && partials.Count > 1 && _tokenCounter.Count(combinedText) > _chunkTokens)
        {
            _logger.LogDebug("Reducing {Count} partial summaries at depth {Depth}.", partials.Count, depth);

            var reduced = new List<string>();
            foreach (var group in GroupPartials(partials))
            {
                var groupRequest = new SummaryRequest(
                    TranscriptFromText(string.Join("\n\n", group), sourceId, language),
                    command.Style,
                    command.Format,
                    "Combine these partial summaries into a shorter intermediate summary. Keep facts and numbers.",
                    command.SystemPrompt,
                    Timestamps: false);

                var groupResult = await provider.SummarizeAsync(groupRequest, cancellationToken).ConfigureAwait(false);
                if (!groupResult.IsSuccess)
                    return groupResult;

                if (groupResult.Usage is not null) usages.Add(groupResult.Usage);
                reduced.Add(groupResult.Content);
            }

            return await ReduceAsync(
                provider,
                reduced,
                command,
                sourceId,
                language,
                usages,
                depth + 1,
                cancellationToken).ConfigureAwait(false);
        }

        var instruction = string.IsNullOrWhiteSpace(command.Instructions)
            ? "The input is a set of partial summaries of one transcript. Combine them into one coherent summary."
            : command.Instructions +
              "\n\nThe input is a set of partial summaries of one transcript. Combine them into one coherent summary.";

        var finalRequest = new SummaryRequest(
            TranscriptFromText(combinedText, sourceId, language),
            command.Style,
            command.Format,
            instruction,
            command.SystemPrompt,
            Timestamps: false);

        var final = await provider.SummarizeAsync(finalRequest, cancellationToken).ConfigureAwait(false);
        if (final.Usage is not null) usages.Add(final.Usage);
        return final;
    }

    private List<List<string>> GroupPartials(IReadOnlyList<string> partials)
    {
        var groups = new List<List<string>>();
        var current = new List<string>();
        var tokens = 0;

        foreach (var partial in partials)
        {
            var estimate = _tokenCounter.Count(partial);
            if (current.Count > 0 && tokens + estimate > _chunkTokens)
            {
                groups.Add(current);
                current = new List<string>();
                tokens = 0;
            }

            current.Add(partial);
            tokens += estimate;
        }

        if (current.Count > 0) groups.Add(current);
        return groups;
    }

    private static Transcript TranscriptFromText(string text, string sourceId, string language) =>
        new(sourceId, language, new[]
        {
            new SubtitleSegment(TimeSpan.Zero, TimeSpan.Zero, text),
        });

    private static TokenUsage? SumUsage(IEnumerable<TokenUsage> usages)
    {
        TokenUsage? total = null;
        foreach (var usage in usages)
        {
            total = total is null
                ? usage
                : new TokenUsage(
                    total.PromptTokens + usage.PromptTokens,
                    total.CompletionTokens + usage.CompletionTokens,
                    total.TotalTokens + usage.TotalTokens);
        }

        return total;
    }

    private async Task<(SummaryResult Result, TokenUsage? FirstUsage)> SummarizeSingleAsync(
        ILlmProvider provider,
        Transcript transcript,
        SummarizeCommand command,
        IProgress<PipelineStage>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(PipelineStage.Summarizing);

        var request = new SummaryRequest(
            transcript,
            command.Style,
            command.Format,
            command.Instructions,
            command.SystemPrompt,
            command.Timestamps);

        var stopwatch = Stopwatch.StartNew();
        var result = await provider.SummarizeAsync(request, cancellationToken).ConfigureAwait(false);
        stopwatch.Stop();

        if (result.IsSuccess && result.Duration is null)
            result = result with { Duration = stopwatch.Elapsed };

        if (result.IsSuccess)
        {
            progress?.Report(PipelineStage.Completed);
            _logger.LogInformation(
                "Summary completed with provider {ProviderId} in {ElapsedMs} ms.",
                result.ProviderId,
                stopwatch.ElapsedMilliseconds);
        }
        else
        {
            _logger.LogWarning(
                "Summarization failed with provider {ProviderId}: {ErrorMessage}",
                result.ProviderId,
                result.ErrorMessage);
        }

        if (result.IsSuccess)
            CalibrateCounter(transcript.ToPlainText(command.Timestamps), result.Usage);

        return (result, result.Usage);
    }

    private static string? TrySaveTranscript(Transcript transcript, string? targetPath, bool timestamps)
    {
        if (string.IsNullOrWhiteSpace(targetPath)) return null;
        if (transcript.Segments.Count == 0 || string.IsNullOrWhiteSpace(transcript.ToPlainText())) return null;

        try
        {
            var target = Path.GetFullPath(targetPath);
            var directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(target, transcript.ToPlainText(timestamps));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not save transcript to '{targetPath}': {ex.Message}";
        }
    }

    private static string? TrySaveVtt(string sourcePath, string targetPath)
    {
        try
        {
            var source = Path.GetFullPath(sourcePath);
            var target = Path.GetFullPath(targetPath);
            var comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            if (string.Equals(source, target, comparison)) return null;

            var directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.Copy(source, target, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not save subtitles to '{targetPath}': {ex.Message}";
        }
    }

    private static string DeriveSourceId(string vttPath)
    {
        var name = Path.GetFileNameWithoutExtension(vttPath);
        var dot = name.LastIndexOf('.');
        if (dot > 0 && IsLanguageTag(name[(dot + 1)..]))
            return name[..dot];
        return name;
    }

    private static bool IsLanguageTag(string value)
    {
        var parts = value.Split('-');
        if (parts[0].Length is < 2 or > 3)
            return false;

        foreach (var part in parts)
        {
            if (part.Length is < 1 or > 8)
                return false;
            foreach (var ch in part)
            {
                if (!char.IsAsciiLetterOrDigit(ch))
                    return false;
            }
        }

        return true;
    }

    private static async Task<string?> TryReadAllTextAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private async Task<(Transcript Transcript, string? RawText, int CacheHits, string? CacheSource)> LoadTranscriptFromVttAsync(
        string vttPath,
        string sourceId,
        string? language,
        IProgress<PipelineStage>? progress,
        CancellationToken cancellationToken)
    {
        var cached = await TryGetTranscriptAsync(sourceId, language ?? string.Empty, cancellationToken).ConfigureAwait(false);
        if (cached is not null)
        {
            _logger.LogDebug("Transcript cache hit for {SourceId}.", sourceId);
            return (cached, null, 1, TranscriptCacheSource);
        }

        var rawText = await TryReadAllTextAsync(vttPath, cancellationToken).ConfigureAwait(false);

        progress?.Report(PipelineStage.Parsing);
        var transcript = await _parser
            .ParseFileAsync(vttPath, sourceId, language, cancellationToken)
            .ConfigureAwait(false);

        await TrySetTranscriptAsync(transcript, cancellationToken).ConfigureAwait(false);
        return (transcript, rawText, 0, null);
    }

    private static TranscriptStats ComputeStats(string? rawText, Transcript transcript, string source, string counterId)
    {
        var cleanText = transcript.ToPlainText(timestamps: false);
        return new TranscriptStats(
            rawText?.Length ?? 0,
            rawText is null ? 0 : CountLines(rawText),
            cleanText.Length,
            CountLines(cleanText))
        {
            Source = source,
            CounterId = counterId,
        };
    }

    private static int CountLines(string text)
    {
        if (text.Length == 0) return 0;

        var lines = 1;
        foreach (var ch in text)
        {
            if (ch == '\n') lines++;
        }

        return lines;
    }

    private async Task<Transcript?> TryGetTranscriptAsync(
        string sourceId,
        string language,
        CancellationToken cancellationToken)
    {
        if (!_enableCache || _refreshCache || _transcriptCache is null) return null;

        try
        {
            return await _transcriptCache
                .GetAsync(sourceId, language, VttParser.ParserVersion, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Transcript cache read failed; continuing without it.");
            return null;
        }
    }

    private async Task TrySetTranscriptAsync(Transcript transcript, CancellationToken cancellationToken)
    {
        if (!_enableCache || _transcriptCache is null) return;

        try
        {
            await _transcriptCache
                .SetAsync(transcript, VttParser.ParserVersion, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Transcript cache write failed; continuing without it.");
        }
    }

    private async Task<SummaryResult?> TryGetSummaryAsync(string key, CancellationToken cancellationToken)
    {
        if (_summaryCache is null) return null;

        try
        {
            return await _summaryCache.GetAsync(key, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Summary cache read failed; continuing without it.");
            return null;
        }
    }

    private async Task TrySetSummaryAsync(string key, SummaryResult result, CancellationToken cancellationToken)
    {
        if (_summaryCache is null) return;

        try
        {
            await _summaryCache.SetAsync(key, result, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Summary cache write failed; continuing without it.");
        }
    }

    private string ComputeSummaryCacheKey(Transcript transcript, SummarizeCommand command)
    {
        var parts = new[]
        {
            transcript.ToPlainText(command.Timestamps),
            command.SystemPrompt ?? string.Empty,
            command.Instructions ?? string.Empty,
            command.Style.ToString(),
            command.Format.ToString(),
            command.Timestamps ? "1" : "0",
            _providerId,
            _modelId ?? string.Empty,
            _chunkTokens.ToString(CultureInfo.InvariantCulture),
            _chunkingEnabled ? "1" : "0",
            _tokenCounter.Id,
        };

        var joined = string.Join('\n', parts);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined)));
    }

    private static bool IsNoSubtitlesFailure(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;

        return message.Contains("no subtitles", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("no automatic captions", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("no .vtt", StringComparison.OrdinalIgnoreCase);
    }

    private void ResetCalibration()
    {
        GetCalibratedCounter()?.Reset();
    }

    private void CalibrateCounter(string referenceText, TokenUsage? usage)
    {
        if (usage is null || usage.PromptTokens <= 0) return;
        GetCalibratedCounter()?.Calibrate(referenceText, usage.PromptTokens);
    }

    private bool NeedsRechunk() =>
        GetCalibratedCounter() is { NeedsRechunk: true };

    private CalibratedTokenCounter? GetCalibratedCounter() => _tokenCounter switch
    {
        CalibratedTokenCounter calibrated => calibrated,
        AutoTokenCounter auto => auto.Calibrated,
        _ => null,
    };

    private IReadOnlyList<Transcript> RechunkAfterCalibration(IReadOnlyList<Transcript> chunks)
    {
        var remaining = chunks.Skip(1).SelectMany(c => c.Segments).ToArray();
        var combined = new Transcript(chunks[0].SourceId, chunks[0].Language, remaining);
        var rechunked = _chunker.Split(combined, _chunkTokens);
        return new[] { chunks[0] }.Concat(rechunked).ToList();
    }

    /// <summary>
    /// Returns a writable directory for the downloaded subtitles. A configured
    /// <c>subtitlesDirectory</c> wins; otherwise falls back from <c>%TEMP%</c> to
    /// <c>%APPDATA%\Beesum\temp</c> and finally to a directory next to the app,
    /// because antivirus/policies and locked-down profiles can make <c>%TEMP%</c>
    /// unwritable.
    /// </summary>
    private (string Path, bool IsTemporary) CreateWorkDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_subtitlesDirectory) &&
            TryPrepareWritableDirectory(_subtitlesDirectory))
        {
            // Downloads from concurrent calls must not share a directory: selection is
            // language-based and would otherwise be able to pick another call's file.
            try
            {
                var callDirectory = Path.Combine(_subtitlesDirectory, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(callDirectory);
                return (callDirectory, true);
            }
            catch (IOException) { /* fall through to the temp locations */ }
            catch (UnauthorizedAccessException) { /* fall through to the temp locations */ }
        }

        try
        {
            var temp = Directory.CreateTempSubdirectory("beesum-");
            return (temp.FullName, true);
        }
        catch (IOException) { /* fall through */ }
        catch (UnauthorizedAccessException) { /* fall through */ }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(appData))
        {
            var appDataTemp = Path.Combine(
                appData, "Beesum", "temp", Guid.NewGuid().ToString("N"));
            if (TryPrepareWritableDirectory(appDataTemp))
                return (appDataTemp, true);
        }

        var localTemp = Path.Combine(
            AppContext.BaseDirectory, "temp", Guid.NewGuid().ToString("N"));
        if (TryPrepareWritableDirectory(localTemp))
            return (localTemp, true);

        throw new IOException(
            "Neither %TEMP%, %APPDATA%\\Beesum\\temp, nor the application directory is writable.");
    }

    private static bool TryPrepareWritableDirectory(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, ".beesum-write-probe-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (NotSupportedException) { return false; }
    }
}
