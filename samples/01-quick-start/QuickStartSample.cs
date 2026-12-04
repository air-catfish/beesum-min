using Beesum.Core;

namespace Beesum.Samples.QuickStart;

/// <summary>
/// Offline sample: clean a local WebVTT file with <see cref="BeesumClient"/>.
/// No API key, network, yt-dlp, or LLM is required.
/// </summary>
public static class QuickStartSample
{
    /// <summary>Runs the sample for <paramref name="vttPath"/>.</summary>
    /// <param name="vttPath">Path to a WebVTT file.</param>
    /// <param name="output">Receives the cleaned transcript on success.</param>
    /// <param name="error">Receives progress/error messages.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>0 on success, 1 when the transcript cannot be produced, 2 for usage errors.</returns>
    public static async Task<int> RunAsync(
        string vttPath,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (!File.Exists(vttPath))
        {
            await error.WriteLineAsync($"Subtitle file not found: {vttPath}").ConfigureAwait(false);
            await error.WriteLineAsync(
                "Usage: dotnet run --project samples/01-quick-start -- <path-to.vtt>")
                .ConfigureAwait(false);
            return 2;
        }

        // The facade owns this DI container. For custom providers, logging, or test
        // doubles, build the container yourself and pass it to new BeesumClient(provider).
        await using var client = BeesumClient.Create(options =>
        {
            options.LlmProviderId = BeesumClient.TranscriptOnlyProviderId;
            options.OllamaBaseUrl = null; // keep the sample offline
        });

        var result = await client
            .GetTranscriptFromFileAsync(vttPath, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            await error.WriteLineAsync($"Error: {result.ErrorMessage}").ConfigureAwait(false);
            return 1;
        }

        await output.WriteLineAsync(result.Content).ConfigureAwait(false);
        await error.WriteLineAsync(
            $"provider={result.ProviderId} chars={result.Content.Length} " +
            $"saved={result.Stats?.SavedPercent.ToString("0.0") ?? "?"}%")
            .ConfigureAwait(false);

        return 0;
    }
}
