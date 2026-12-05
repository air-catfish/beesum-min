using Beesum.Core.Abstractions;
using Beesum.Core.Models;

namespace Beesum.Core.Transcription;

/// <summary>
/// Default <see cref="ITranscriptionService"/> that is never configured; the pipeline
/// skips the whisper fallback when this is the active service.
/// </summary>
internal sealed class NullTranscriptionService : ITranscriptionService
{
    /// <inheritdoc />
    public bool IsConfigured => false;

    /// <inheritdoc />
    public Task<Transcript> TranscribeAsync(
        string mediaPath,
        string? language,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("No transcription service is configured.");
}
