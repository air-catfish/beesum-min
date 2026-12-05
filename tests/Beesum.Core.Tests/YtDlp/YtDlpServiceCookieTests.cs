using Beesum.Core.YtDlp;
using Beesum.Testing;
using Xunit;

namespace Beesum.Core.Tests.YtDlp;

/// <summary>
/// Cookie sources are first-class options: they reach yt-dlp as
/// <c>--cookies</c> or <c>--cookies-from-browser</c>, the file wins when both are
/// set, and HTTP 429 becomes an actionable error.
/// </summary>
public class YtDlpServiceCookieTests
{
    private const string YtDlpPath = "yt-dlp";
    private const string Url = "https://www.youtube.com/watch?v=abc123";

    private static YtDlpService CreateService(
        InMemoryProcessRunner runner,
        string? cookiesFile = null,
        string? cookiesFromBrowser = null,
        List<string>? warnings = null) =>
        new(runner,
            new StaticYtDlpPathResolver(YtDlpPath),
            cookiesFile: cookiesFile,
            cookiesFromBrowser: cookiesFromBrowser,
            warn: warnings is null ? null : warnings.Add);

    [Fact]
    public async Task GetInfoAsync_CookiesFile_AddsCookiesArgumentBeforeUrl()
    {
        const string json = """{"id":"abc","title":"t","duration":1}""";
        var runner = new InMemoryProcessRunner().EnqueueResult(0, json);

        await CreateService(runner, cookiesFile: @"C:\cookies.txt")
            .GetInfoAsync(Url, CancellationToken.None);

        var inv = Assert.Single(runner.Invocations);
        Assert.Equal(
            new[]
            {
                "--dump-json", "--no-playlist", "--skip-download",
                "--cookies", @"C:\cookies.txt",
                "--", Url,
            },
            inv.Arguments);
    }

    [Fact]
    public async Task DownloadSubtitlesAsync_CookiesFromBrowser_AddsBrowserArgumentBeforeUrl()
    {
        var tempDir = CreateTempDir();
        try
        {
            File.WriteAllText(Path.Combine(tempDir, "abc123.en.vtt"), "WEBVTT\n\n");
            var runner = new InMemoryProcessRunner().EnqueueResult(0);

            await CreateService(runner, cookiesFromBrowser: "firefox")
                .DownloadSubtitlesAsync(Url, tempDir, CancellationToken.None);

            var inv = Assert.Single(runner.Invocations);
            Assert.Equal(
                new[]
                {
                    "--write-subs", "--write-auto-subs",
                    "--sub-format", "vtt",
                    "--sub-langs", "en",
                    "--skip-download", "--no-playlist",
                    "--force-overwrites",
                    "-o", "%(id)s.%(ext)s",
                    "--cookies-from-browser", "firefox",
                    "--", Url,
                },
                inv.Arguments);
        }
        finally { Directory.Delete(tempDir, recursive: true); }
    }

    [Fact]
    public async Task DownloadSubtitlesAsync_BothSources_UsesFileAndWarns()
    {
        var tempDir = CreateTempDir();
        try
        {
            File.WriteAllText(Path.Combine(tempDir, "abc123.en.vtt"), "WEBVTT\n\n");
            var runner = new InMemoryProcessRunner().EnqueueResult(0);
            var warnings = new List<string>();

            await CreateService(runner, @"C:\cookies.txt", "firefox", warnings)
                .DownloadSubtitlesAsync(Url, tempDir, CancellationToken.None);

            var inv = Assert.Single(runner.Invocations);
            Assert.Contains("--cookies", inv.Arguments);
            Assert.Contains(@"C:\cookies.txt", inv.Arguments);
            Assert.DoesNotContain("--cookies-from-browser", inv.Arguments);

            var warning = Assert.Single(warnings);
            Assert.Contains("cookies", warning, StringComparison.OrdinalIgnoreCase);
        }
        finally { Directory.Delete(tempDir, recursive: true); }
    }

    [Fact]
    public async Task DownloadSubtitlesAsync_RateLimited_ExplainsCookiesAndProxy()
    {
        var tempDir = CreateTempDir();
        try
        {
            const string stderr =
                "ERROR: Unable to download video subtitles for 'en': HTTP Error 429: Too Many Requests";
            var runner = new InMemoryProcessRunner().EnqueueResult(1, string.Empty, stderr);

            var result = await CreateService(runner)
                .DownloadSubtitlesAsync(Url, tempDir, CancellationToken.None);

            Assert.False(result.IsSuccess);
            Assert.NotNull(result.ErrorMessage);
            Assert.Contains("429", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("BEESUM_COOKIES_FROM_BROWSER=firefox", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("BEESUM_COOKIES_FILE", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("BEESUM_PROXY", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains(stderr, result.ErrorMessage, StringComparison.Ordinal);
        }
        finally { Directory.Delete(tempDir, recursive: true); }
    }

    [Fact]
    public async Task DownloadSubtitlesAsync_OtherFailure_DoesNotMentionCookies()
    {
        var tempDir = CreateTempDir();
        try
        {
            var runner = new InMemoryProcessRunner()
                .EnqueueResult(1, string.Empty, "ERROR: video unavailable");

            var result = await CreateService(runner)
                .DownloadSubtitlesAsync(Url, tempDir, CancellationToken.None);

            Assert.False(result.IsSuccess);
            Assert.Contains("video unavailable", result.ErrorMessage, StringComparison.Ordinal);
            Assert.DoesNotContain("BEESUM_COOKIES_FROM_BROWSER", result.ErrorMessage, StringComparison.Ordinal);
        }
        finally { Directory.Delete(tempDir, recursive: true); }
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "beesum-cookies-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}
