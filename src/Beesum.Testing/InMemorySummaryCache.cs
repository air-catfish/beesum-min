using System.Collections.Concurrent;
using Beesum.Core.Abstractions;
using Beesum.Core.Models;

namespace Beesum.Testing;

/// <summary>In-memory <see cref="ISummaryCache"/> for tests.</summary>
public sealed class InMemorySummaryCache : ISummaryCache
{
    private readonly ConcurrentDictionary<string, SummaryResult> _items = new();

    /// <summary>Cached summaries, exposed for assertions.</summary>
    public IReadOnlyCollection<SummaryResult> Items => _items.Values.ToList();

    /// <inheritdoc />
    public Task<SummaryResult?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(
            _items.TryGetValue(key, out var result) ? result : null);
    }

    /// <inheritdoc />
    public Task SetAsync(string key, SummaryResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        cancellationToken.ThrowIfCancellationRequested();
        _items[key] = result;
        return Task.CompletedTask;
    }
}
