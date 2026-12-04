using Beesum.Core.Net;
using Xunit;

namespace Beesum.Core.Tests.Net;

public class UrlPolicyTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=abc")]
    [InlineData("https://vimeo.com/123456789")]
    [InlineData("https://www.ted.com/talks/some_talk")]
    [InlineData("http://vimeo.com/12345")]
    [InlineData("https://example.org/a/b?c=d")]
    public void UntrustedClient_AcceptsPublicHttpUrls(string url)
    {
        Assert.True(UrlPolicy.TryValidate(url, UrlPolicyOptions.UntrustedClient, out var uri, out var error));
        Assert.NotNull(uri);
        Assert.Null(error);
    }

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.org/file")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a url")]
    [InlineData("")]
    [InlineData("   ")]
    public void RejectsUnsupportedSchemesAndGarbage(string url)
    {
        Assert.False(UrlPolicy.TryValidate(url, UrlPolicyOptions.LocalUser, out _, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void RejectsEmbeddedCredentials()
    {
        Assert.False(UrlPolicy.TryValidate(
            "https://user:secret@example.org/video",
            UrlPolicyOptions.LocalUser,
            out _,
            out var error));

        Assert.Contains("credentials", error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("http://127.0.0.1:9000/video")]
    [InlineData("http://localhost:9000/video")]
    [InlineData("http://[::1]:9000/video")]
    [InlineData("http://192.168.1.10/video")]
    [InlineData("http://10.0.0.5/video")]
    [InlineData("http://172.16.0.1/video")]
    [InlineData("http://100.64.0.1/video")]
    [InlineData("http://devbox/video")]
    [InlineData("http://media.lan/video")]
    public void UntrustedClient_BlocksLocalTargets(string url)
    {
        Assert.False(UrlPolicy.TryValidate(url, UrlPolicyOptions.UntrustedClient, out _, out _));
    }

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("http://[fe80::1]/video")]
    [InlineData("http://metadata.goog/computeMetadata/v1/")]
    [InlineData("http://metadata.google.internal/computeMetadata/v1/")]
    [InlineData("http://instance-data/latest/meta-data/")]
    public void BlocksLinkLocalAndMetadataAddressesEvenForLocalUsers(string url)
    {
        Assert.False(UrlPolicy.TryValidate(url, UrlPolicyOptions.LocalUser, out _, out var error));
        Assert.Contains("blocked", error, StringComparison.OrdinalIgnoreCase);

        Assert.False(UrlPolicy.TryValidate(url, UrlPolicyOptions.UntrustedClient, out _, out _));
    }

    [Theory]
    [InlineData("http://127.0.0.1:9000/video")]
    [InlineData("http://localhost:9000/video")]
    [InlineData("http://192.168.1.10/video")]
    public void LocalUser_AllowsLoopbackAndPrivateTargets(string url)
    {
        Assert.True(UrlPolicy.TryValidate(url, UrlPolicyOptions.LocalUser, out _, out _));
    }
}
