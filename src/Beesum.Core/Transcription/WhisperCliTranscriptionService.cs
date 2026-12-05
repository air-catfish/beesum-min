using System.Text.RegularExpressions;
using Beesum.Core.Abstractions;
using Beesum.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Beesum.Core.Transcription;

/// <summary>
/// Runs the whisper CLI through <see cref="IProcessRunner"/>, reads the WebVTT it
/// writes, and parses it with <see cref="ISubtitleParser"/>.
/// </summary>
internal sealed class WhisperCliTranscriptionService : ITranscriptionService
{
    private readonly IProcessRunner _runner;
    private readonly ISubtitleParser _parser;
    private readonly string _whisperPath;
    private readonly string? _modelPath;
    private readonly string? _language;
    private readonly IReadOnlyList<string> _extraArgs;
    private readonly ILogger<WhisperCliTranscriptionService> _logger;

    /// <summary>Creates a service that invokes the whisper executable at <paramref name="whisperPath"/>.</summary>
    /// <param name="runner">Process runner used to invoke whisper.</param>
    /// <param name="parser">Parser for the WebVTT whisper produces.</param>
    /// <param name="whisperPath">Path to the whisper executable.</param>
    /// <param name="modelPath">Optional model name or <c>.pt</c> path for <c>--model</c>.</param>
    /// <param name="language">Optional language hint for <c>--language</c>.</param>
    /// <param name="extraArgs">Optional extra arguments appended to every whisper call.</param>
    /// <param name="logger">Optional logger; <c>null</c> uses a no-op logger.</param>
    public WhisperCliTranscriptionService(
        IProcessRunner runner,
        ISubtitleParser parser,
        string whisperPath,
        string? modelPath = null,
        string? language = null,
        IReadOnlyList<string>? extraArgs = null,
        ILogger<WhisperCliTranscriptionService>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentException.ThrowIfNullOrWhiteSpace(whisperPath);
        _runner = runner;
        _parser = parser;
        _whisperPath = whisperPath;
        _modelPath = modelPath;
        _language = language;
        _extraArgs = extraArgs ?? Array.Empty<string>();
        _logger = logger ?? NullLogger<WhisperCliTranscriptionService>.Instance;
    }

    /// <inheritdoc />
    public bool IsConfigured => true;

    /// <inheritdoc />
    public async Task<Transcript> TranscribeAsync(
        string mediaPath,
        string? language,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mediaPath);
        cancellationToken.ThrowIfCancellationRequested();

        var outputDir = Path.Combine(
            Path.GetTempPath(), "beesum-whisper-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDir);

        try
        {
            var args = new List<string>
            {
                mediaPath,
                "--output_format", "vtt",
                "--output_dir", outputDir,
            };

            if (!string.IsNullOrWhiteSpace(_modelPath))
            {
                args.Add("--model");
                args.Add(_modelPath);
            }

            var effectiveLanguage = language ?? _language;
            if (!string.IsNullOrWhiteSpace(effectiveLanguage))
            {
                args.Add("--language");
                args.Add(effectiveLanguage);
            }

            foreach (var arg in _extraArgs)
                args.Add(arg);

            var result = await _runner
                .RunAsync(_whisperPath, args, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (result.ExitCode != 0)
            {
                var error = Sanitize(result.StandardError);
                _logger.LogWarning(
                    "whisper failed with exit code {ExitCode}.",
                    result.ExitCode);
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(error)
                        ? $"whisper exited with code {result.ExitCode}."
                        : error);
            }

            var vttPath = Directory
                .EnumerateFiles(outputDir, "*.vtt", SearchOption.TopDirectoryOnly)
                .FirstOrDefault();
            if (vttPath is null)
                throw new InvalidOperationException("whisper produced no .vtt file.");

            // The media file is named after the video id (<id>.wav), so the basename is
            // the stable source id used by the transcript cache.
            var sourceId = Path.GetFileNameWithoutExtension(mediaPath);
            return await _parser
                .ParseFileAsync(vttPath, sourceId, effectiveLanguage, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            try { Directory.Delete(outputDir, recursive: true); }
            catch (IOException) { /* best effort */ }
            catch (UnauthorizedAccessException) { /* best effort */ }
        }
    }

    private static string Sanitize(string value)
    {
        var cleaned = Regex.Replace(value, @"\x1B\[[0-9;]*[A-Za-z]", string.Empty).Trim();
        return cleaned.Length <= 300 ? cleaned : cleaned[..300] + "...";
    }
}
