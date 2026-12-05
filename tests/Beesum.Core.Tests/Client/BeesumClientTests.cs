using Beesum.Core.Abstractions;
using Beesum.Core.DependencyInjection;
using Beesum.Core.Models;
using Beesum.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
namespace Beesum.Core.Tests.Client;

public class BeesumClientTests
{
    private static string CreateVtt(string text = "Hello from the client.")
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "beesum-client-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        var path = Path.Combine(directory, "abc.en.vtt");
        File.WriteAllText(
            path,
            $"WEBVTT\n\n00:00:00.000 --> 00:00:02.000\n{text}\n");
        return path;
    }

    private static void DeleteVtt(string path) =>
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);

    [Fact]
    public async Task Create_GetTranscriptFromFile_ReturnsCleanTranscript()
    {
        var vtt = CreateVtt();
        try
        {
            await using var client = BeesumClient.Create(options => { options.OllamaBaseUrl = null; options.EnableCache = false; });

            var result = await client.GetTranscriptFromFileAsync(vtt);

            Assert.True(result.IsSuccess);
            Assert.Equal("Hello from the client.", result.Content);
            Assert.Equal(BeesumClient.TranscriptOnlyProviderId, result.ProviderId);
            Assert.NotNull(result.Stats);
            Assert.True(result.Stats!.SavedPercent > 0);
        }
        finally
        {
            DeleteVtt(vtt);
        }
    }

    [Fact]
    public async Task WrappedProvider_ConfiguredProviderSummarizes_TranscriptStaysLocal()
    {
        var vtt = CreateVtt();
        try
        {
            var fake = new InMemoryLlmProvider("fake", "Fake")
            {
                Result = new SummaryResult(true, "summary", "fake"),
            };

            var services = new ServiceCollection();
            services.AddBeesum(options =>
            {
                options.YtDlpPath = "yt-dlp";
                options.OllamaBaseUrl = null;
                options.LlmProviderId = "fake";
                options.EnableCache = false;
            });
            services.AddSingleton<ILlmProvider>(fake);

            await using var provider = services.BuildServiceProvider();
            await using var client = new BeesumClient(provider);

            var transcript = await client.GetTranscriptFromFileAsync(vtt);

            Assert.True(transcript.IsSuccess);
            Assert.Equal("Hello from the client.", transcript.Content);
            Assert.Equal(BeesumClient.TranscriptOnlyProviderId, transcript.ProviderId);
            Assert.Equal(0, fake.SummarizeCallCount);

            var summary = await client.SummarizeFileAsync(vtt);

            Assert.True(summary.IsSuccess);
            Assert.Equal("summary", summary.Content);
            Assert.Equal("fake", summary.ProviderId);
            Assert.Equal(1, fake.SummarizeCallCount);
        }
        finally
        {
            DeleteVtt(vtt);
        }
    }

    [Fact]
    public async Task SummarizeFile_ForwardsStyleFormatAndInstructions()
    {
        var vtt = CreateVtt();
        try
        {
            var fake = new InMemoryLlmProvider("fake", "Fake");

            var services = new ServiceCollection();
            services.AddBeesum(options =>
            {
                options.YtDlpPath = "yt-dlp";
                options.OllamaBaseUrl = null;
                options.LlmProviderId = "fake";
                options.EnableCache = false;
            });
            services.AddSingleton<ILlmProvider>(fake);

            await using var provider = services.BuildServiceProvider();
            await using var client = new BeesumClient(provider);

            await client.SummarizeFileAsync(
                vtt,
                PromptStyle.Historian,
                OutputFormat.PlainText,
                "Be brief.");

            var request = Assert.Single(fake.Requests);
            Assert.Equal(PromptStyle.Historian, request.Style);
            Assert.Equal(OutputFormat.PlainText, request.Format);
            Assert.Equal("Be brief.", request.Instructions);
        }
        finally
        {
            DeleteVtt(vtt);
        }
    }

    [Fact]
    public async Task GetTranscript_BlankUrl_Throws()
    {
        await using var client = BeesumClient.Create(options => { options.OllamaBaseUrl = null; options.EnableCache = false; });

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetTranscriptAsync(" "));
    }

    [Fact]
    public async Task GetTranscript_AlreadyCancelled_Throws()
    {
        await using var client = BeesumClient.Create(options => { options.OllamaBaseUrl = null; options.EnableCache = false; });
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetTranscriptAsync(
                "https://example.com/watch?v=abc",
                cancellationToken: cts.Token));
    }

    [Fact]
    public async Task GetTranscript_MissingFile_ReturnsFailure()
    {
        await using var client = BeesumClient.Create(options => { options.OllamaBaseUrl = null; options.EnableCache = false; });
        var missing = Path.Combine(
            Path.GetTempPath(),
            "beesum-missing-" + Guid.NewGuid().ToString("N") + ".vtt");

        var result = await client.GetTranscriptFromFileAsync(missing);

        Assert.False(result.IsSuccess);
        Assert.Contains("not found", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConcurrentCalls_ReturnIndependentResults()
    {
        var paths = Enumerable.Range(0, 6)
            .Select(index => CreateVtt($"Concurrent transcript {index}."))
            .ToArray();

        try
        {
            await using var client = BeesumClient.Create(options => { options.OllamaBaseUrl = null; options.EnableCache = false; });

            var results = await Task.WhenAll(
                paths.Select(path => client.GetTranscriptFromFileAsync(path)));

            for (var index = 0; index < results.Length; index++)
            {
                Assert.True(results[index].IsSuccess);
                Assert.Equal($"Concurrent transcript {index}.", results[index].Content);
            }
        }
        finally
        {
            foreach (var path in paths)
            {
                DeleteVtt(path);
            }
        }
    }

    [Fact]
    public async Task DisposeAsync_WrappedProvider_IsNotDisposed()
    {
        var services = new ServiceCollection();
        services.AddBeesum(options => options.OllamaBaseUrl = null);
        services.AddBeesumTesting();
        await using var provider = services.BuildServiceProvider();

        var client = new BeesumClient(provider);
        await client.DisposeAsync();

        Assert.NotNull(provider.GetService<ISummarizerPipeline>());
    }
}
