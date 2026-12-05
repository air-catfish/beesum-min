using Beesum.Core.Models;

namespace Beesum.Core.Abstractions;

/// <summary>Transcribes an audio or video file into a parsed transcript.</summary>
public interface ITranscriptionService
{
    /// <summary>
    /// <c>true</c> when this service is configured and can be used as a fallback;
    /// <c>false</c> for the default no-op implementation.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>Transcribes <paramref name="mediaPath"/> into a <see cref="Transcript"/>.</summary>
    /// <param name="mediaPath">Path to the audio/video file.</param>
    /// <param name="language">Optional language hint; <c>null</c> lets the service decide.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The parsed transcript. Failures are thrown as exceptions for the pipeline to convert.</returns>
    Task<Transcript> TranscribeAsync(
        string mediaPath,
        string? language,
        CancellationToken cancellationToken = default);
}
