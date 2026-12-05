using Beesum.Core.Abstractions;
using Beesum.Core.Models;

namespace Beesum.Testing;

/// <summary>Configurable <see cref="ITranscriptionService"/> for tests.</summary>
public sealed class InMemoryTranscriptionService : ITranscriptionService
{
    /// <summary>Whether the service reports itself as configured.</summary>
    public bool IsConfigured { get; set; } = true;

    /// <summary>Result returned by <see cref="TranscribeAsync"/>.</summary>
    public Transcript TranscribeResult { get; set; } =
        new("src", "en", Array.Empty<SubtitleSegment>());

    /// <summary>Calls to <see cref="TranscribeAsync"/>, in order.</summary>
    public List<(string MediaPath, string? Language)> TranscribeCalls { get; } = new();

    /// <inheritdoc />
    public Task<Transcript> TranscribeAsync(
        string mediaPath,
        string? language,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mediaPath);
        cancellationToken.ThrowIfCancellationRequested();
        TranscribeCalls.Add((mediaPath, language));
        return Task.FromResult(TranscribeResult);
    }
}
