using Beesum.Core.Abstractions;
using Beesum.Core.Tokens;
using Beesum.Core.Transcription;
using Microsoft.Extensions.Logging;

namespace Beesum.Core.Pipeline;

/// <inheritdoc cref="ISummarizerPipelineFactory" />
internal sealed class SummarizerPipelineFactory : ISummarizerPipelineFactory
{
    private readonly IYtDlpService _ytDlp;
    private readonly ISubtitleParser _parser;
    private readonly IReadOnlyList<ILlmProvider> _providers;
    private readonly string? _subtitlesDirectory;
    private readonly ILogger<SummarizerPipeline>? _logger;
    private readonly bool _chunkingEnabled;
    private readonly int _chunkTokens;
    private readonly ITokenCounter _tokenCounter;
    private readonly ITranscriptCache? _transcriptCache;
    private readonly ISummaryCache? _summaryCache;
    private readonly ITranscriptionService _transcriptionService;
    private readonly bool _enableCache;
    private readonly bool _refreshCache;
    private readonly string? _modelId;

    public SummarizerPipelineFactory(
        IYtDlpService ytDlp,
        ISubtitleParser parser,
        IEnumerable<ILlmProvider> providers,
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

        _ytDlp = ytDlp;
        _parser = parser;
        _providers = providers.ToList();
        _subtitlesDirectory = subtitlesDirectory;
        _logger = logger;
        _chunkingEnabled = chunkingEnabled;
        _chunkTokens = chunkTokens;
        _tokenCounter = tokenCounter ?? new HeuristicTokenCounter();
        _transcriptCache = transcriptCache;
        _summaryCache = summaryCache;
        _transcriptionService = transcriptionService ?? new NullTranscriptionService();
        _enableCache = enableCache;
        _refreshCache = refreshCache;
        _modelId = modelId;
    }

    /// <inheritdoc />
    public ISummarizerPipeline Create(string providerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);

        return new SummarizerPipeline(
            _ytDlp,
            _parser,
            _providers,
            providerId,
            _subtitlesDirectory,
            _logger,
            _chunkingEnabled,
            _chunkTokens,
            _tokenCounter,
            _transcriptCache,
            _summaryCache,
            _transcriptionService,
            _enableCache,
            _refreshCache,
            _modelId);
    }
}
