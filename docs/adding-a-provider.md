# Adding a provider

A backend is one interface:

```csharp
public interface ILlmProvider
{
    string Id { get; }
    string DisplayName { get; }

    Task<LlmAvailability> ProbeAsync(CancellationToken cancellationToken = default);

    Task<SummaryResult> SummarizeAsync(
        SummaryRequest request,
        CancellationToken cancellationToken = default);
}
```

The pipeline resolves one provider by `Id` (CLI `--provider`, or
`BeesumOptions.LlmProviderId`) and calls `SummarizeAsync`. Style, format, and
transcript all arrive inside `SummaryRequest`.

Built-in providers are internal. `TranscriptOnlyLlmProvider` is public.

## Implementation

Put it in your own project. Register the HTTP client under a name; the factory
makes it cheap and thread-safe.

```csharp
public sealed class MyBackendLlmProvider : ILlmProvider
{
    private readonly IHttpClientFactory _clients;

    public MyBackendLlmProvider(IHttpClientFactory clients) => _clients = clients;

    public string Id => "my-backend";
    public string DisplayName => "My Backend";

    public Task<LlmAvailability> ProbeAsync(CancellationToken ct = default) =>
        Task.FromResult(new LlmAvailability(true));

    public async Task<SummaryResult> SummarizeAsync(SummaryRequest request, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));

        var prompt = LlmPrompts.BuildSystemPrompt(request);
        try
        {
            using var response = await _clients.CreateClient("my-backend").PostAsJsonAsync(
                "/v1/complete",
                new { prompt, text = request.Transcript.ToPlainText() },
                timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                return new SummaryResult(false, string.Empty, Id, $"HTTP {(int)response.StatusCode}");
            }

            var body = await response.Content.ReadFromJsonAsync<Reply>(timeout.Token);
            return new SummaryResult(true, body!.Text, Id);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new SummaryResult(false, string.Empty, Id, "Summarize timed out.");
        }
    }

    private sealed record Reply(string Text);
}
```

`LlmPrompts.BuildSystemPrompt(request)` already applies style, format, and
instructions, so you do not reimplement them. Fill `ModelName`, `Usage`, and
`Duration` when the backend reports them; `--json` exposes all three.

Return expected failures as `SummaryResult(false, ...)`. Throw only for bugs.
Never log keys or transcript text.

## Registration

```csharp
services.AddBeesum(o => o.LlmProviderId = "my-backend");
services.AddHttpClient("my-backend");
services.AddSingleton<ILlmProvider, MyBackendLlmProvider>();
```

The pipeline factory enumerates `ILlmProvider` registrations when it is
resolved, so the order of `AddBeesum` and your registration does not matter. To
switch at run time, use `ISummarizerPipelineFactory.Create("my-backend")`.

```powershell
dotnet run --project src\Beesum.Min.Cli -- --local-vtt samples/demo/smoke.vtt --provider my-backend
```

A missing registration fails with `LLM provider 'my-backend' is not registered.`

## Tests

`Beesum.Testing` has the doubles, no mocking library needed:

```csharp
var handler = new InMemoryHttpMessageHandler().EnqueueJson("""{"text":"summary"}""");
var provider = new MyBackendLlmProvider(new InMemoryHttpClientFactory(handler));

var result = await provider.SummarizeAsync(
    new SummaryRequest(transcript, PromptStyle.Neutral, OutputFormat.PlainText));

Assert.True(result.IsSuccess);
Assert.Equal("summary", result.Content);
```

Cover success, a non-2xx response, malformed JSON, and a timeout.

## Checklist

- `Id` is lowercase, stable, and unique.
- Every HTTP call has a timeout and honors cancellation.
- Expected failures return a failed `SummaryResult`.
- No secrets or transcripts in logs or exception messages.
- Registered in DI and reachable through `--provider`.
