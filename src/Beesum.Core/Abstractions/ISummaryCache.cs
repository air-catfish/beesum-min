using Beesum.Core.Models;

namespace Beesum.Core.Abstractions;

/// <summary>
/// Cache of finished summaries. The key is computed by the caller (a SHA-256 over the
/// transcript and every option that shapes the result), so this contract stays a plain
/// read/write store.
/// </summary>
public interface ISummaryCache
{
    /// <summary>Retrieves a cached summary, or <c>null</c> on miss or corruption.</summary>
    Task<SummaryResult?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Stores a summary under <paramref name="key"/>.</summary>
    Task SetAsync(string key, SummaryResult result, CancellationToken cancellationToken = default);
}
