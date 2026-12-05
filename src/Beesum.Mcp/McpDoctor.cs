using Beesum.Core.Abstractions;
using Beesum.Core.Storage;
using Beesum.Core.YtDlp;
using Microsoft.Extensions.DependencyInjection;

namespace Beesum.Mcp;

/// <summary>
/// <c>beesum-mcp --doctor</c>: checks yt-dlp discovery, the transcript cache
/// directory, and the configured provider. Prints the same summary shape as
/// <c>beesum-min doctor</c> and exits non-zero when a required check fails.
/// </summary>
internal static class McpDoctor
{
    public static async Task<int> RunAsync(
        IServiceProvider services,
        TextWriter output,
        Func<string, string?>? readEnvironment = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(output);
        readEnvironment ??= Environment.GetEnvironmentVariable;

        var checks = new List<DoctorCheck>
        {
            new("beesum-mcp", DoctorStatus.Ok, McpServer.Version),
        };

        var runner = services.GetRequiredService<IProcessRunner>();
        var resolver = services.GetRequiredService<IYtDlpPathResolver>();

        YtDlpResolution? resolution = null;
        string? resolverError = null;
        try
        {
            resolution = await resolver.ResolveAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            resolverError = ex.Message;
        }

        if (resolverError is not null)
        {
            checks.Add(new("yt-dlp", DoctorStatus.Fail, resolverError));
        }
        else if (resolution is null)
        {
            checks.Add(new(
                "yt-dlp",
                DoctorStatus.Fail,
                "not found; install it, set BEESUM_YTDLP_PATH, or place it in tools/"));
        }
        else
        {
            var version = await TryVersionAsync(runner, resolution.Path, cancellationToken).ConfigureAwait(false);
            checks.Add(version is null
                ? new("yt-dlp", DoctorStatus.Fail, $"could not run {resolution.Path}")
                : new("yt-dlp", DoctorStatus.Ok, $"{version} ({resolution.Source}, {resolution.Path})"));
        }

        checks.Add(CacheCheck());
        checks.Add(ProviderCheck(McpOptions.DefaultProvider, readEnvironment));

        var healthy = checks.All(check => check.Status != DoctorStatus.Fail);

        await output.WriteLineAsync($"beesum-mcp doctor {McpServer.Version}").ConfigureAwait(false);
        foreach (var check in checks)
        {
            var marker = check.Status switch
            {
                DoctorStatus.Ok => "ok  ",
                DoctorStatus.Warn => "warn",
                _ => "fail",
            };
            await output.WriteLineAsync($"[{marker}] {check.Name}: {check.Detail}").ConfigureAwait(false);
        }

        await output.WriteLineAsync(healthy
            ? "Environment looks usable."
            : "At least one required check failed.").ConfigureAwait(false);

        return healthy ? 0 : 1;
    }

    private static async Task<string?> TryVersionAsync(
        IProcessRunner runner,
        string fileName,
        CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));

            var result = await runner.RunAsync(
                fileName,
                new[] { "--version" },
                cancellationToken: timeout.Token).ConfigureAwait(false);

            if (result.ExitCode != 0) return null;

            return result.StandardOutput
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            return null;
        }
    }

    private static DoctorCheck CacheCheck()
    {
        var directory = StoragePaths.Default().TranscriptsDirectory;
        var probe = Path.Combine(directory, "doctor-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return new DoctorCheck("cache", DoctorStatus.Ok, directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new DoctorCheck("cache", DoctorStatus.Fail, $"not writable: {ex.Message}");
        }
    }

    private static DoctorCheck ProviderCheck(string provider, Func<string, string?> readEnvironment)
    {
        var variable = provider switch
        {
            "openai-compatible" => "OPENAI_API_KEY",
            "anthropic" => "ANTHROPIC_API_KEY",
            "gemini" => "GEMINI_API_KEY or GOOGLE_API_KEY",
            _ => null,
        };

        if (variable is null)
            return new DoctorCheck("provider", DoctorStatus.Ok, $"{provider} needs no key");

        if (provider == "gemini")
        {
            var gemini = readEnvironment("GEMINI_API_KEY");
            var google = readEnvironment("GOOGLE_API_KEY");
            return string.IsNullOrWhiteSpace(gemini) && string.IsNullOrWhiteSpace(google)
                ? new DoctorCheck("provider", DoctorStatus.Warn, $"{provider}: GEMINI_API_KEY is not set")
                : new DoctorCheck("provider", DoctorStatus.Ok, $"{provider}: GEMINI_API_KEY is set");
        }

        return string.IsNullOrWhiteSpace(readEnvironment(variable))
            ? new DoctorCheck("provider", DoctorStatus.Warn, $"{provider}: {variable} is not set")
            : new DoctorCheck("provider", DoctorStatus.Ok, $"{provider}: {variable} is set");
    }

    private sealed record DoctorCheck(string Name, DoctorStatus Status, string Detail);

    private enum DoctorStatus
    {
        Ok,
        Warn,
        Fail,
    }
}
