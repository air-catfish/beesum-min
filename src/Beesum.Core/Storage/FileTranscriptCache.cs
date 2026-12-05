using System.Text.Json;
using Beesum.Core.Abstractions;
using Beesum.Core.Models;

namespace Beesum.Core.Storage;

/// <summary>
/// <see cref="ITranscriptCache"/> storing one JSON file per transcript.
/// </summary>
internal sealed class FileTranscriptCache : ITranscriptCache, IDisposable
{
    private readonly string _directory;
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Creates a cache rooted at <paramref name="directory"/>.</summary>
    public FileTranscriptCache(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    /// <inheritdoc />
    public async Task<Transcript?> GetAsync(
        string sourceId,
        string language,
        string parserVersion,
        CancellationToken cancellationToken = default)
    {
        var path = GetPath(sourceId, language, parserVersion);
        if (!File.Exists(path)) return null;

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer
                .DeserializeAsync<Transcript>(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
    }

    /// <inheritdoc />
    public async Task SetAsync(
        Transcript transcript,
        string parserVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transcript);
        Directory.CreateDirectory(_directory);
        StoragePermissions.PrivateDirectory(_directory);

        var path = GetPath(transcript.SourceId, transcript.Language, parserVersion);
        var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer
                    .SerializeAsync(stream, transcript, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            StoragePermissions.PrivateFile(tempPath);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); }
                catch (IOException) { /* best effort */ }
                catch (UnauthorizedAccessException) { /* best effort */ }
            }
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(
        string sourceId,
        string language,
        string parserVersion,
        CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var path = GetPath(sourceId, language, parserVersion);
            if (File.Exists(path))
                File.Delete(path);
        }
        finally
        {
            _lock.Release();
        }
    }

    private string GetPath(string sourceId, string language, string parserVersion)
    {
        var safeId = Sanitize(sourceId);
        var safeLang = Sanitize(language);
        var safeVersion = Sanitize(parserVersion);
        return Path.Combine(_directory, $"{safeId}.{safeLang}.{safeVersion}.json");
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrEmpty(value)) return "_";
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (!char.IsLetterOrDigit(c) && c != '.' && c != '_' && c != '-')
                chars[i] = '_';
        }
        return new string(chars);
    }

    public void Dispose() => _lock.Dispose();
}
