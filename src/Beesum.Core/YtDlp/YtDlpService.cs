using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Beesum.Core.Abstractions;
using Beesum.Core.Models;
using Beesum.Core.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Beesum.Core.YtDlp;

/// <inheritdoc cref="IYtDlpService" />
internal sealed class YtDlpService : IYtDlpService
{
    private static readonly TimeSpan InfoTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);
    private const string NotFoundMessage =
        "yt-dlp not found. Install it in PATH, place it in tools/ next to the app, or pass --yt-dlp.";

    private readonly IProcessRunner _runner;
    private readonly IYtDlpPathResolver _pathResolver;
    private readonly IReadOnlyList<string> _extraArgs;
    private readonly IReadOnlyList<string> _subtitleLanguages;
    private readonly HttpClient? _httpClient;
    private readonly ILogger<YtDlpService> _logger;

    /// <summary>Creates a service backed by a path resolver.</summary>
    /// <param name="runner">Process runner used to invoke yt-dlp.</param>
    /// <param name="pathResolver">Resolver locating the yt-dlp executable.</param>
    /// <param name="httpClient">Optional HTTP client used by <see cref="CheckForUpdatesAsync"/>.</param>
    /// <param name="extraArgs">
    /// Optional extra arguments inserted before the URL (or at the end for non-URL calls),
    /// e.g. <c>--proxy</c> or <c>--cookies-from-browser</c>.
    /// </param>
    /// <param name="logger">Optional logger; <c>null</c> uses a no-op logger.</param>
    /// <param name="subtitleLanguages">Subtitle language selectors for yt-dlp; defaults to <c>en</c>.</param>
    public YtDlpService(
        IProcessRunner runner,
        IYtDlpPathResolver pathResolver,
        HttpClient? httpClient = null,
        IReadOnlyList<string>? extraArgs = null,
        ILogger<YtDlpService>? logger = null,
        IReadOnlyList<string>? subtitleLanguages = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(pathResolver);
        _runner = runner;
        _pathResolver = pathResolver;
        _httpClient = httpClient;
        _extraArgs = extraArgs ?? Array.Empty<string>();
        _subtitleLanguages = subtitleLanguages is { Count: > 0 }
            ? subtitleLanguages
            : new[] { "en" };
        _logger = logger ?? NullLogger<YtDlpService>.Instance;
    }

    /// <inheritdoc />
    public async Task<VideoInfo?> GetInfoAsync(
        [SuppressMessage("Design", "CA1054:URI parameters should not be strings",
            Justification = "yt-dlp consumes URLs as plain strings.")]
        string url,
        CancellationToken cancellationToken = default)
    {
        if (!IsSupportedUrl(url)) return null;

        var resolution = await SafeResolveAsync(cancellationToken).ConfigureAwait(false);
        if (resolution is null) return null;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(InfoTimeout);

        var args = new List<string> { "--dump-json", "--no-playlist", "--skip-download" };
        args.AddRange(_extraArgs);
        args.Add("--");
        args.Add(url);

        ProcessResult result;
        try
        {
            result = await _runner.RunAsync(
                resolution.Path,
                args,
                cancellationToken: cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "yt-dlp info lookup failed.");
            return null;
        }

        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StandardOutput))
            return null;

        var firstLine = result.StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();
        if (firstLine is null) return null;

        try
        {
            using var doc = JsonDocument.Parse(firstLine);
            var root = doc.RootElement;

            var id = TryGetString(root, "id");
            var title = TryGetString(root, "title");
            if (id is null || title is null) return null;

            var duration = TimeSpan.Zero;
            if (root.TryGetProperty("duration", out var durProp) &&
                durProp.ValueKind == JsonValueKind.Number &&
                durProp.TryGetDouble(out var seconds))
            {
                duration = TimeSpan.FromSeconds(seconds);
            }

            return new VideoInfo(
                id,
                title,
                duration,
                Author: TryGetString(root, "uploader"),
                ThumbnailUrl: TryGetString(root, "thumbnail"));
        }
        catch (JsonException) { return null; }
    }

    /// <inheritdoc />
    public async Task<bool> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        if (_httpClient is null) return false;

        var resolution = await SafeResolveAsync(cancellationToken).ConfigureAwait(false);
        if (resolution is null || resolution.Source != YtDlpSource.Managed)
            return false;

        string localVersion;
        try
        {
            var args = new List<string> { "--version" };
            args.AddRange(_extraArgs);

            var versionResult = await _runner.RunAsync(
                resolution.Path,
                args,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (versionResult.ExitCode != 0) return false;
            localVersion = versionResult.StandardOutput.Trim();
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return false;
        }
        catch (Exception) { return false; }

        if (string.IsNullOrEmpty(localVersion)) return false;

        string? remoteVersion;
        try
        {
            using var response = await _httpClient
                .GetAsync("https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest", cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;
            var body = await response.Content
                .ReadAsStringAsync(cancellationToken)
                .ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            remoteVersion = TryGetString(doc.RootElement, "tag_name");
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return false;
        }
        catch (Exception) { return false; }

        if (string.IsNullOrEmpty(remoteVersion)) return false;

        return !string.Equals(localVersion, remoteVersion, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public async Task<bool> UpdateAsync(CancellationToken cancellationToken = default)
    {
        var resolution = await SafeResolveAsync(cancellationToken).ConfigureAwait(false);
        if (resolution is null || resolution.Source != YtDlpSource.Managed)
            return false;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(UpdateTimeout);

        try
        {
            var args = new List<string> { "-U" };
            args.AddRange(_extraArgs);

            var result = await _runner.RunAsync(
                resolution.Path,
                args,
                cancellationToken: cts.Token).ConfigureAwait(false);
            return result.ExitCode == 0;
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return false;
        }
        catch (Exception) { return false; }
    }

    /// <inheritdoc />
    public Task<SubtitleDownloadResult> DownloadSubtitlesAsync(
        [SuppressMessage("Design", "CA1054:URI parameters should not be strings",
            Justification = "yt-dlp consumes URLs as plain strings.")]
        string url,
        string outputDirectory,
        CancellationToken cancellationToken = default) =>
        DownloadSubtitlesAsync(url, outputDirectory, null, cancellationToken);

    /// <inheritdoc />
    public async Task<SubtitleDownloadResult> DownloadSubtitlesAsync(
        [SuppressMessage("Design", "CA1054:URI parameters should not be strings",
            Justification = "yt-dlp consumes URLs as plain strings.")]
        string url,
        string outputDirectory,
        IReadOnlyList<string>? languages,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            return new SubtitleDownloadResult(false, ErrorMessage: "URL is empty.");
        if (!UrlPolicy.TryValidate(url, UrlPolicyOptions.LocalUser, out _, out var urlError))
            return new SubtitleDownloadResult(false, ErrorMessage: urlError);
        if (string.IsNullOrWhiteSpace(outputDirectory))
            return new SubtitleDownloadResult(false, ErrorMessage: "Output directory is empty.");

        var selectors = languages is { Count: > 0 } ? languages : _subtitleLanguages;
        if (languages is { Count: > 0 })
        {
            foreach (var selector in languages)
            {
                if (!IsValidLanguageSelector(selector))
                {
                    return new SubtitleDownloadResult(
                        false,
                        ErrorMessage: $"Invalid subtitle language '{selector}'. " +
                                      "Use codes such as en, ru, en-US, ja-orig or en.*.");
                }
            }
        }

        var resolution = await SafeResolveAsync(cancellationToken).ConfigureAwait(false);
        if (resolution is null)
        {
            _logger.LogWarning("yt-dlp executable was not resolved.");
            return new SubtitleDownloadResult(false, ErrorMessage: NotFoundMessage);
        }

        Directory.CreateDirectory(outputDirectory);

        // A persistent subtitle directory may already contain files from earlier runs.
        // Only files written by this invocation are eligible, so a failed download can
        // never silently return another video's transcript.
        var startTime = DateTime.UtcNow.AddSeconds(-2); // tolerate coarse file-system timestamps
        var existingFiles = SnapshotSubtitleFiles(outputDirectory);

        var args = new List<string>
        {
            "--write-subs",
            "--write-auto-subs",
            "--sub-format", "vtt",
            "--sub-langs", string.Join(",", selectors),
            "--skip-download",
            "--no-playlist",
            "--force-overwrites",
            "-o", "%(id)s.%(ext)s",
        };
        args.AddRange(_extraArgs);
        args.Add("--");
        args.Add(url);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(DownloadTimeout);

        ProcessResult result;
        try
        {
            result = await _runner.RunAsync(
                resolution.Path,
                args,
                workingDirectory: outputDirectory,
                cancellationToken: cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return new SubtitleDownloadResult(false, ErrorMessage: "Subtitle download timed out.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "yt-dlp subtitle download could not be started.");
            return new SubtitleDownloadResult(false, ErrorMessage: SanitizeProcessError(ex.Message));
        }

        if (result.ExitCode != 0)
        {
            _logger.LogWarning("yt-dlp subtitle download failed with exit code {ExitCode}.", result.ExitCode);
            var err = string.IsNullOrWhiteSpace(result.StandardError)
                ? $"yt-dlp exited with code {result.ExitCode}."
                : SanitizeProcessError(result.StandardError);
            return new SubtitleDownloadResult(false, ErrorMessage: err);
        }

        var vttFiles = FindProducedSubtitleFiles(outputDirectory, existingFiles, startTime);
        if (vttFiles.Count == 0)
        {
            // Some sites only expose SRT subtitles; yt-dlp writes them
            // as-is when no WebVTT track exists. Convert them ourselves so ffmpeg is
            // not required.
            vttFiles = ConvertProducedSrtFiles(outputDirectory, existingFiles, startTime);
        }

        var vttFile = SelectSubtitleFile(vttFiles, selectors);
        if (vttFile is null)
        {
            _logger.LogWarning("yt-dlp produced no new .vtt file.");
            var hint = await DescribeAvailableLanguagesAsync(resolution.Path, url, selectors, cancellationToken)
                .ConfigureAwait(false);
            return new SubtitleDownloadResult(false, ErrorMessage: "No .vtt file was produced." + hint);
        }

        if (selectors.Any(selector => string.Equals(selector, "all", StringComparison.OrdinalIgnoreCase)) &&
            vttFiles.Count > 1)
        {
            var availableLanguages = vttFiles
                .Select(ExtractLanguage)
                .Where(language => !string.IsNullOrWhiteSpace(language))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(language => language, StringComparer.Ordinal)
                .ToList();
            if (availableLanguages.Count > 1)
            {
                return new SubtitleDownloadResult(
                    false,
                    ErrorMessage:
                        $"yt-dlp downloaded {availableLanguages.Count} subtitle languages ({string.Join(", ", availableLanguages)}). " +
                        $"Pick one with --sub-langs, for example --sub-langs {availableLanguages[0]}.");
            }
        }

        _logger.LogDebug("Subtitles downloaded from yt-dlp.");
        return new SubtitleDownloadResult(true, vttFile, ExtractLanguage(vttFile));
    }

    /// <inheritdoc />
    public async Task<SubtitleDownloadResult> DownloadAudioAsync(
        [SuppressMessage("Design", "CA1054:URI parameters should not be strings",
            Justification = "yt-dlp consumes URLs as plain strings.")]
        string url,
        string outputDirectory,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            return new SubtitleDownloadResult(false, ErrorMessage: "URL is empty.");
        if (!UrlPolicy.TryValidate(url, UrlPolicyOptions.LocalUser, out _, out var urlError))
            return new SubtitleDownloadResult(false, ErrorMessage: urlError);
        if (string.IsNullOrWhiteSpace(outputDirectory))
            return new SubtitleDownloadResult(false, ErrorMessage: "Output directory is empty.");

        var resolution = await SafeResolveAsync(cancellationToken).ConfigureAwait(false);
        if (resolution is null)
        {
            _logger.LogWarning("yt-dlp executable was not resolved.");
            return new SubtitleDownloadResult(false, ErrorMessage: NotFoundMessage);
        }

        Directory.CreateDirectory(outputDirectory);

        var args = new List<string>
        {
            "-f", "bestaudio",
            "--extract-audio",
            "--audio-format", "wav",
            "--no-playlist",
            "--force-overwrites",
            "-o", "%(id)s.%(ext)s",
        };
        args.AddRange(_extraArgs);
        args.Add("--");
        args.Add(url);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(DownloadTimeout);

        ProcessResult result;
        try
        {
            result = await _runner.RunAsync(
                resolution.Path,
                args,
                workingDirectory: outputDirectory,
                cancellationToken: cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return new SubtitleDownloadResult(false, ErrorMessage: "Audio download timed out.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "yt-dlp audio download could not be started.");
            return new SubtitleDownloadResult(false, ErrorMessage: SanitizeProcessError(ex.Message));
        }

        if (result.ExitCode != 0)
        {
            var err = string.IsNullOrWhiteSpace(result.StandardError)
                ? string.Empty
                : SanitizeProcessError(result.StandardError);
            if (LooksLikeMissingFfmpeg(err))
            {
                return new SubtitleDownloadResult(
                    false,
                    ErrorMessage:
                        "yt-dlp needs ffmpeg to extract audio (--extract-audio). Install ffmpeg and try again.");
            }

            return new SubtitleDownloadResult(
                false,
                ErrorMessage: string.IsNullOrWhiteSpace(err)
                    ? $"yt-dlp exited with code {result.ExitCode}."
                    : err);
        }

        var wavFiles = Directory
            .EnumerateFiles(outputDirectory, "*.wav", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFullPath)
            .ToList();
        if (wavFiles.Count == 0)
        {
            return new SubtitleDownloadResult(false, ErrorMessage: "yt-dlp produced no audio file.");
        }

        _logger.LogDebug("Audio downloaded from yt-dlp.");
        return new SubtitleDownloadResult(true, wavFiles[0]);
    }

    private static bool LooksLikeMissingFfmpeg(string error) =>
        error.Contains("ffmpeg", StringComparison.OrdinalIgnoreCase) ||
        error.Contains("ffprobe", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidLanguageSelector(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 20 || !char.IsAsciiLetterOrDigit(value[0]))
            return false;

        foreach (var ch in value)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '_' or '*' or '-'))
                return false;
        }

        return true;
    }

    /// <summary>
    /// After an empty download, asks yt-dlp which subtitle languages the video has so the
    /// caller gets an actionable message. Returns an empty string when that is unknown.
    /// </summary>
    private async Task<string> DescribeAvailableLanguagesAsync(
        string executable,
        string url,
        IReadOnlyList<string> requested,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(InfoTimeout);

        var args = new List<string> { "--dump-json", "--no-playlist", "--skip-download" };
        args.AddRange(_extraArgs);
        args.Add("--");
        args.Add(url);

        try
        {
            var result = await _runner.RunAsync(
                executable,
                args,
                cancellationToken: cts.Token).ConfigureAwait(false);
            if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StandardOutput))
                return string.Empty;

            var firstLine = result.StandardOutput
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();
            if (firstLine is null) return string.Empty;

            using var doc = JsonDocument.Parse(firstLine);
            var manual = PropertyNames(doc.RootElement, "subtitles")
                .Where(name => !string.Equals(name, "live_chat", StringComparison.Ordinal))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();
            var automatic = PropertyNames(doc.RootElement, "automatic_captions")
                .Where(name => name.EndsWith("-orig", StringComparison.Ordinal))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            return FormatAvailableLanguages(requested, manual, automatic);
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static IEnumerable<string> PropertyNames(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Object
            ? value.EnumerateObject().Select(p => p.Name)
            : Enumerable.Empty<string>();

    private static string FormatAvailableLanguages(
        IReadOnlyList<string> requested,
        IReadOnlyList<string> manual,
        IReadOnlyList<string> automatic)
    {
        const int MaxListed = 20;
        var asked = string.Join(",", requested);

        if (manual.Count == 0 && automatic.Count == 0)
            return $" No subtitles for '{asked}'; the video has no subtitles or automatic captions.";

        var parts = new List<string>();
        if (manual.Count > 0)
            parts.Add("manual subtitles: " + string.Join(", ", manual.Take(MaxListed)));
        if (automatic.Count > 0)
            parts.Add("automatic captions (original language): " + string.Join(", ", automatic.Take(MaxListed)));

        return $" No subtitles for '{asked}'. Available: {string.Join("; ", parts)}. Pass one of these as the language.";
    }

    private static bool IsSupportedUrl(string value) =>
        UrlPolicy.TryValidate(value, UrlPolicyOptions.LocalUser, out _, out _);

    /// <summary>Absolute paths of the subtitle files that already existed before a run.</summary>
    private static HashSet<string> SnapshotSubtitleFiles(string directory) =>
        Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly)
            .Where(IsSubtitleFile)
            .Select(Path.GetFullPath)
            .ToHashSet(PathComparer);

    private static bool IsSubtitleFile(string path) =>
        path.EndsWith(".vtt", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".srt", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Converts SRT files written by the current invocation to WebVTT and returns
    /// their absolute paths.
    /// </summary>
    private List<string> ConvertProducedSrtFiles(
        string directory,
        HashSet<string> existingFiles,
        DateTime startTimeUtc)
    {
        var converted = new List<string>();

        foreach (var srtPath in Directory.EnumerateFiles(directory, "*.srt", SearchOption.TopDirectoryOnly))
        {
            var fullPath = Path.GetFullPath(srtPath);
            if (existingFiles.Contains(fullPath) && File.GetLastWriteTimeUtc(fullPath) < startTimeUtc)
                continue;

            var vttPath = Path.ChangeExtension(fullPath, ".vtt");
            try
            {
                var vtt = ConvertSrtToVtt(File.ReadAllText(fullPath));
                File.WriteAllText(vttPath, vtt, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                converted.Add(vttPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Failed to convert an SRT subtitle to WebVTT.");
            }
        }

        return converted;
    }

    private static string ConvertSrtToVtt(string srt)
    {
        if (srt.TrimStart('\uFEFF', ' ', '\t', '\r', '\n')
                .StartsWith("WEBVTT", StringComparison.Ordinal))
        {
            return srt;
        }

        var normalized = srt.Replace("\r\n", "\n").Replace('\r', '\n');
        // "00:00:01,000 --> 00:00:02,500" becomes "00:00:01.000 --> 00:00:02.500".
        var timestamps = Regex.Replace(
            normalized,
            @"(\d{2}:\d{2}:\d{2}),(\d{3})",
            "$1.$2");
        return "WEBVTT\n\n" + timestamps;
    }

    private static string SanitizeProcessError(string value)
    {
        var cleaned = Regex.Replace(value, @"\x1B\[[0-9;]*[A-Za-z]", string.Empty).Trim();
        return cleaned.Length <= 300 ? cleaned : cleaned[..300] + "...";
    }

    /// <summary>
    /// Returns the <c>.vtt</c> files written by the current invocation: new names, or
    /// existing names whose timestamp is not older than the run.
    /// </summary>
    private static List<string> FindProducedSubtitleFiles(
        string directory,
        HashSet<string> existingFiles,
        DateTime startTimeUtc) =>
        Directory.EnumerateFiles(directory, "*.vtt", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFullPath)
            .Where(path =>
                !existingFiles.Contains(path) ||
                File.GetLastWriteTimeUtc(path) >= startTimeUtc)
            .ToList();

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private async Task<YtDlpResolution?> SafeResolveAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _pathResolver.ResolveAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return null; }
    }

    private static string? TryGetString(JsonElement root, string propertyName) =>
        root.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    internal static string? SelectSubtitleFile(
        IReadOnlyList<string> files,
        IReadOnlyList<string> languages)
    {
        var ordered = files
            .OrderBy(file => ExtractLanguage(file) ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(file => file, PathComparer)
            .ToList();

        foreach (var language in languages)
        {
            var selector = language.Trim();
            if (selector.Length == 0) continue;

            // "all" is handled by the caller: it is ambiguous when several languages
            // were downloaded, so never pick one silently here.
            if (string.Equals(selector, "all", StringComparison.OrdinalIgnoreCase))
                continue;

            if (selector.EndsWith(".*", StringComparison.Ordinal))
            {
                var prefix = selector[..^2];
                var match = ordered.FirstOrDefault(file =>
                    ExtractLanguage(file) is { } actual &&
                    (string.Equals(actual, prefix, StringComparison.OrdinalIgnoreCase) ||
                     actual.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase)));

                if (match is not null) return match;
                continue;
            }

            var exact = ordered.FirstOrDefault(file =>
                string.Equals(ExtractLanguage(file), selector, StringComparison.OrdinalIgnoreCase));

            if (exact is not null) return exact;
        }

        return ordered.Count > 0 ? ordered[0] : null;
    }

    private static string? ExtractLanguage(string vttPath)
    {
        var name = Path.GetFileNameWithoutExtension(vttPath);
        var dot = name.LastIndexOf('.');
        return dot >= 0 && dot < name.Length - 1
            ? name[(dot + 1)..]
            : null;
    }
}
