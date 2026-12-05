using Beesum.Core;
using Beesum.Core.Llm;
using Beesum.Mcp;
using Xunit;

namespace Beesum.Mcp.Tests;

/// <summary>Environment variables are the only MCP configuration surface; every one parses.</summary>
public class McpOptionsTests
{
    private static BeesumOptions Read(params (string Name, string Value)[] values)
    {
        var environment = values.ToDictionary(
            value => value.Name,
            value => value.Value,
            StringComparer.Ordinal);

        var options = new BeesumOptions();
        McpOptions.Configure(options, name => environment.GetValueOrDefault(name));
        return options;
    }

    [Fact]
    public void Configure_CookiesFile_IsForwarded()
    {
        var options = Read(("BEESUM_COOKIES_FILE", @"C:\cookies.txt"));

        Assert.Equal(@"C:\cookies.txt", options.CookiesFile);
        Assert.Null(options.CookiesFromBrowser);
    }

    [Fact]
    public void Configure_CookiesFromBrowser_IsForwarded()
    {
        var options = Read(("BEESUM_COOKIES_FROM_BROWSER", "firefox"));

        Assert.Equal("firefox", options.CookiesFromBrowser);
        Assert.Null(options.CookiesFile);
    }

    [Fact]
    public void Configure_YtDlpPath_IsForwarded()
    {
        var options = Read(("BEESUM_YTDLP_PATH", @"C:\tools\yt-dlp.exe"));

        Assert.Equal(@"C:\tools\yt-dlp.exe", options.YtDlpPath);
    }

    [Fact]
    public void Configure_NoCookieVariables_LeavesBothNull()
    {
        var options = Read();

        Assert.Null(options.CookiesFile);
        Assert.Null(options.CookiesFromBrowser);
        Assert.Null(options.YtDlpPath);
    }

    [Fact]
    public void Configure_ProviderAlias_IsNormalized()
    {
        var options = Read(("BEESUM_PROVIDER", "openai"));

        Assert.Equal(ProviderIds.OpenAiCompatible, options.LlmProviderId);
    }

    [Fact]
    public void Configure_CookieVariables_DoNotBecomeRawExtraArgs()
    {
        var options = Read(
            ("BEESUM_COOKIES_FILE", @"C:\cookies.txt"),
            ("BEESUM_COOKIES_FROM_BROWSER", "firefox"));

        Assert.DoesNotContain("--cookies", options.YtDlpExtraArgs);
        Assert.DoesNotContain("--cookies-from-browser", options.YtDlpExtraArgs);
    }
}
