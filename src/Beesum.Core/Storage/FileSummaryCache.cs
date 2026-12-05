using System.Text.Json;
using Beesum.Core.Abstractions;
using Beesum.Core.Models;

namespace Beesum.Core.Storage;

/// <summary>
/// <see cref="ISummaryCache"/> storing one JSON file per summary, keyed by the
/// caller-computed hash.
/// </summary>
internal sealed class FileSummaryCache : ISummaryCache, IDisposable
{
    private readonly string _directory;
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Creates a cache rooted at <paramref name="directory"/>.</summary>
    public FileSummaryCache(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    /// <inheritdoc />
    public async Task<SummaryResult?> GetAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        var path = GetPath(key);
        if (!File.Exists(path)) return null;

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer
                .DeserializeAsync<SummaryResult>(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
    }

    /// <inheritdoc />
    public async Task SetAsync(
        string key,
        SummaryResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        Directory.CreateDirectory(_directory);
        StoragePermissions.PrivateDirectory(_directory);

        var path = GetPath(key);
        var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer
                    .SerializeAsync(stream, result, cancellationToken: cancellationToken)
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

    private string GetPath(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Path.Combine(_directory, key + ".json");
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();
}
