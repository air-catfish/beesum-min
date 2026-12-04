using Beesum.Samples.QuickStart;
using Xunit;

namespace Beesum.Samples.Tests;

public class QuickStartSampleTests
{
    private static string WriteVtt()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "beesum-sample-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        var path = Path.Combine(directory, "sample.en.vtt");
        File.WriteAllText(
            path,
            "WEBVTT\n\n00:00:00.000 --> 00:00:02.000\nHello from the sample.\n");
        return path;
    }

    [Fact]
    public async Task RunAsync_LocalVtt_PrintsTranscriptAndSucceeds()
    {
        var path = WriteVtt();
        try
        {
            var output = new StringWriter();
            var error = new StringWriter();

            var exitCode = await QuickStartSample.RunAsync(path, output, error);

            Assert.Equal(0, exitCode);
            Assert.Contains("Hello from the sample.", output.ToString(), StringComparison.Ordinal);
            Assert.Contains("provider=transcript-only", error.ToString(), StringComparison.Ordinal);
            Assert.Contains("saved=", error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_MissingFile_ReturnsUsageError()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var missing = Path.Combine(
            Path.GetTempPath(),
            "beesum-missing-" + Guid.NewGuid().ToString("N") + ".vtt");

        var exitCode = await QuickStartSample.RunAsync(missing, output, error);

        Assert.Equal(2, exitCode);
        Assert.Empty(output.ToString());
        Assert.Contains("Subtitle file not found", error.ToString(), StringComparison.Ordinal);
        Assert.Contains(
            "dotnet run --project samples/01-quick-start",
            error.ToString(),
            StringComparison.Ordinal);
    }
}
