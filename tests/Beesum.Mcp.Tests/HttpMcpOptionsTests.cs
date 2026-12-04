using Beesum.Mcp;
using Xunit;

namespace Beesum.Mcp.Tests;

public class HttpMcpOptionsTests
{
    [Fact]
    public void Parse_HttpOnly_UsesLoopbackDefaults()
    {
        Assert.True(HttpMcpOptionsParser.TryParse(["--http"], null, out var options, out var error));

        Assert.Null(error);
        Assert.True(options.Enabled);
        Assert.Equal(8080, options.Port);
        Assert.Equal("127.0.0.1", options.BindAddress);
        Assert.Null(options.BearerToken);
        Assert.True(options.IsLoopback);
    }

    [Fact]
    public void Parse_PortBindAndToken_AreApplied()
    {
        Assert.True(HttpMcpOptionsParser.TryParse(
            ["--http", "--port", "9090", "--bind", "0.0.0.0", "--http-token", "long-enough-token"],
            null,
            out var options,
            out var error));

        Assert.Null(error);
        Assert.Equal(9090, options.Port);
        Assert.Equal("0.0.0.0", options.BindAddress);
        Assert.Equal("long-enough-token", options.BearerToken);
        Assert.False(options.IsLoopback);
    }

    [Fact]
    public void Parse_InlineValues_AreSupported()
    {
        Assert.True(HttpMcpOptionsParser.TryParse(
            ["--http", "--port=9001", "--bind=127.0.0.1", "--http-token=another-token"],
            null,
            out var options,
            out var error));

        Assert.Null(error);
        Assert.Equal(9001, options.Port);
        Assert.Equal("another-token", options.BearerToken);
    }

    [Fact]
    public void Parse_EnvironmentToken_IsUsed()
    {
        Assert.True(HttpMcpOptionsParser.TryParse(
            ["--http", "--bind", "0.0.0.0"],
            "environment-token",
            out var options,
            out var error));

        Assert.Null(error);
        Assert.Equal("environment-token", options.BearerToken);
    }

    [Fact]
    public void Parse_NonLoopbackWithoutToken_Fails()
    {
        Assert.False(HttpMcpOptionsParser.TryParse(
            ["--http", "--bind", "0.0.0.0"],
            null,
            out _,
            out var error));

        Assert.Contains("requires a bearer token", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_HttpOptionsWithoutHttp_Fail()
    {
        Assert.False(HttpMcpOptionsParser.TryParse(
            ["--port", "8080"],
            null,
            out _,
            out var error));

        Assert.Contains("require --http", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_InvalidPort_Fails()
    {
        Assert.False(HttpMcpOptionsParser.TryParse(
            ["--http", "--port", "70000"],
            null,
            out _,
            out var error));

        Assert.Contains("--port", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnknownOption_Fails()
    {
        Assert.False(HttpMcpOptionsParser.TryParse(
            ["--http", "--wat"],
            null,
            out _,
            out var error));

        Assert.Contains("Unknown option", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ShortToken_Fails()
    {
        Assert.False(HttpMcpOptionsParser.TryParse(
            ["--http", "--http-token", "short"],
            null,
            out _,
            out var error));

        Assert.Contains("at least 8", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_NoArguments_DisablesHttp()
    {
        Assert.True(HttpMcpOptionsParser.TryParse([], null, out var options, out var error));

        Assert.Null(error);
        Assert.False(options.Enabled);
    }
}
