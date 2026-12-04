using Beesum.Core.Abstractions;
using Beesum.Core.DependencyInjection;
using Beesum.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Beesum.Core;

/// <summary>
/// Convenience facade for the common case: a cleaned transcript or a summary in one call.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create"/> builds a private service provider with
/// <see cref="ServiceCollectionExtensions.AddBeesum"/>; the
/// <see cref="BeesumClient(IServiceProvider)"/> constructor wraps a provider you configure
/// yourself (custom <see cref="ILlmProvider"/> registrations, logging,
/// <c>Beesum.Testing</c> doubles, ...). The DI path stays fully available:
/// <see cref="Services"/> exposes the provider, and <see cref="DisposeAsync"/> only disposes
/// a provider that the client created.
/// </para>
/// <para>
/// Instances are thread-safe. Calls create or reuse stateless pipelines, so independent
/// requests can run concurrently. Expected failures (missing subtitles, HTTP errors) come
/// back as <see cref="SummaryResult.IsSuccess"/> = <c>false</c>; an
/// <see cref="OperationCanceledException"/> from the supplied token is not caught.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using var client = BeesumClient.Create(options => options.OllamaBaseUrl = null);
/// var transcript = await client.GetTranscriptAsync(
///     "https://www.youtube.com/watch?v=...",
///     cancellationToken: cancellationToken);
///
/// if (!transcript.IsSuccess)
/// {
///     Console.Error.WriteLine(transcript.ErrorMessage);
///     return;
/// }
///
/// Console.WriteLine(transcript.Content);
/// </code>
/// </example>
public sealed class BeesumClient : IAsyncDisposable
{
    /// <summary>Id of the built-in provider that returns the cleaned transcript.</summary>
    public const string TranscriptOnlyProviderId = "transcript-only";

    private readonly IServiceProvider _services;
    private readonly ServiceProvider? _ownedServices;
    private readonly ISummarizerPipelineFactory _pipelines;
    private readonly ISummarizerPipeline _pipeline;

    /// <summary>
    /// Wraps an existing service provider. The caller keeps ownership: disposing the client
    /// does not dispose <paramref name="services"/>.
    /// </summary>
    /// <param name="services">
    /// Provider built from <see cref="ServiceCollectionExtensions.AddBeesum"/>; it must
    /// resolve <see cref="ISummarizerPipeline"/> and <see cref="ISummarizerPipelineFactory"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <c>null</c>.</exception>
    public BeesumClient(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _services = services;
        _pipelines = services.GetRequiredService<ISummarizerPipelineFactory>();
        _pipeline = services.GetRequiredService<ISummarizerPipeline>();
    }

    private BeesumClient(ServiceProvider services)
        : this((IServiceProvider)services)
    {
        _ownedServices = services;
    }

    /// <summary>
    /// Creates a client with a private service provider configured exactly like
    /// <see cref="ServiceCollectionExtensions.AddBeesum"/>.
    /// </summary>
    /// <param name="configure">
    /// Optional configuration callback; <c>null</c> uses the defaults (transcript-only
    /// provider, Ollama registered but unused, auto-detected yt-dlp).
    /// </param>
    /// <returns>A new client. Dispose it with <c>await using</c>.</returns>
    /// <example>
    /// <code>
    /// await using var client = BeesumClient.Create(options =>
    /// {
    ///     options.LlmProviderId = "ollama";
    ///     options.OllamaModel = "llama3.2";
    /// });
    /// </code>
    /// </example>
    public static BeesumClient Create(Action<BeesumOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddBeesum(configure);
        return new BeesumClient(services.BuildServiceProvider());
    }

    /// <summary>
    /// The underlying service provider, for advanced scenarios (custom providers,
    /// <c>IOptions&lt;BeesumOptions&gt;</c>, diagnostics). Do not dispose it yourself.
    /// </summary>
    public IServiceProvider Services => _services;

    /// <summary>
    /// Downloads (or reads) subtitles, cleans them, and returns the transcript text without
    /// calling an LLM.
    /// </summary>
    /// <param name="url">Any absolute http(s) URL that yt-dlp supports.</param>
    /// <param name="timestamps">Prefix each cue with <c>[hh:mm:ss]</c>.</param>
    /// <param name="cancellationToken">Stops download, parsing, and cleanup promptly.</param>
    /// <returns>
    /// A successful result whose <see cref="SummaryResult.Content"/> is the cleaned
    /// transcript and whose <see cref="SummaryResult.ProviderId"/> is
    /// <see cref="TranscriptOnlyProviderId"/>; <see cref="SummaryResult.Stats"/> carries the
    /// raw-versus-clean measurements.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="url"/> is blank.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<SummaryResult> GetTranscriptAsync(
        string url,
        bool timestamps = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        return GetTranscriptAsync(
            new SummarizeCommand(
                url,
                PromptStyle.Neutral,
                OutputFormat.PlainText,
                Timestamps: timestamps),
            progress: null,
            cancellationToken);
    }

    /// <summary>
    /// Parses a local <c>.vtt</c> file and returns the cleaned transcript text without
    /// calling an LLM and without touching the network.
    /// </summary>
    /// <param name="vttPath">Path to a WebVTT file.</param>
    /// <param name="timestamps">Prefix each cue with <c>[hh:mm:ss]</c>.</param>
    /// <param name="cancellationToken">Stops parsing promptly.</param>
    /// <returns>A result shaped like <see cref="GetTranscriptAsync(string, bool, CancellationToken)"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="vttPath"/> is blank.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<SummaryResult> GetTranscriptFromFileAsync(
        string vttPath,
        bool timestamps = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vttPath);

        return GetTranscriptAsync(
            new SummarizeCommand(
                string.Empty,
                PromptStyle.Neutral,
                OutputFormat.PlainText,
                LocalVttPath: vttPath,
                Timestamps: timestamps),
            progress: null,
            cancellationToken);
    }

    /// <summary>
    /// Runs a fully specified transcript request with the built-in
    /// <see cref="TranscriptOnlyProviderId"/> provider. Use it when you need clipping,
    /// language selection, saved files, progress, or a pre-parsed transcript.
    /// </summary>
    /// <param name="command">Request; <see cref="SummarizeCommand.Style"/> and
    /// <see cref="SummarizeCommand.Format"/> are ignored for the transcript-only provider.</param>
    /// <param name="progress">Optional stage sink.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The cleaned transcript in <see cref="SummaryResult.Content"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is <c>null</c>.</exception>
    public Task<SummaryResult> GetTranscriptAsync(
        SummarizeCommand command,
        IProgress<PipelineStage>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return _pipelines
            .Create(TranscriptOnlyProviderId)
            .RunAsync(command, progress, cancellationToken);
    }

    /// <summary>
    /// Summarizes the subtitles of a URL with the provider configured in
    /// <see cref="BeesumOptions.LlmProviderId"/>.
    /// </summary>
    /// <param name="url">Any absolute http(s) URL that yt-dlp supports.</param>
    /// <param name="style">Summary style.</param>
    /// <param name="format">Output format.</param>
    /// <param name="instructions">Extra prompt instructions, appended to the built prompt.</param>
    /// <param name="cancellationToken">Cancellation token; stops the download and the LLM call.</param>
    /// <returns>The summary result; check <see cref="SummaryResult.IsSuccess"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="url"/> is blank.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<SummaryResult> SummarizeAsync(
        string url,
        PromptStyle style = PromptStyle.Neutral,
        OutputFormat format = OutputFormat.Markdown,
        string? instructions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        return SummarizeAsync(
            new SummarizeCommand(url, style, format, Instructions: instructions),
            progress: null,
            cancellationToken);
    }

    /// <summary>
    /// Summarizes a local <c>.vtt</c> file with the provider configured in
    /// <see cref="BeesumOptions.LlmProviderId"/>; no network is used unless the provider is
    /// remote.
    /// </summary>
    /// <param name="vttPath">Path to a WebVTT file.</param>
    /// <param name="style">Summary style.</param>
    /// <param name="format">Output format.</param>
    /// <param name="instructions">Extra prompt instructions, appended to the built prompt.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The summary result; check <see cref="SummaryResult.IsSuccess"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="vttPath"/> is blank.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<SummaryResult> SummarizeFileAsync(
        string vttPath,
        PromptStyle style = PromptStyle.Neutral,
        OutputFormat format = OutputFormat.Markdown,
        string? instructions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vttPath);

        return SummarizeAsync(
            new SummarizeCommand(
                string.Empty,
                style,
                format,
                LocalVttPath: vttPath,
                Instructions: instructions),
            progress: null,
            cancellationToken);
    }

    /// <summary>
    /// Runs a fully specified summary request with the configured provider.
    /// </summary>
    /// <param name="command">Request; see <see cref="SummarizeCommand"/> for clipping,
    /// saved files, pre-parsed transcripts, and language selection.</param>
    /// <param name="progress">Optional stage sink.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The summary result; check <see cref="SummaryResult.IsSuccess"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is <c>null</c>.</exception>
    public Task<SummaryResult> SummarizeAsync(
        SummarizeCommand command,
        IProgress<PipelineStage>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return _pipeline.RunAsync(command, progress, cancellationToken);
    }

    /// <summary>
    /// Disposes the private service provider created by <see cref="Create"/>. A provider
    /// passed to the constructor is left alone.
    /// </summary>
    /// <returns>A task that completes when the owned provider is disposed.</returns>
    public ValueTask DisposeAsync() =>
        _ownedServices is null ? ValueTask.CompletedTask : _ownedServices.DisposeAsync();
}
