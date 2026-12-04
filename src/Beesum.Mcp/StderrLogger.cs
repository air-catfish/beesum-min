using Microsoft.Extensions.Logging;

namespace Beesum.Mcp;

/// <summary>
/// Minimal logger for the MCP host. MCP reserves stdout for protocol messages, so
/// warnings and errors go to stderr; lower levels are ignored.
/// </summary>
internal sealed class StderrLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;

        var message = $"{DateTimeOffset.UtcNow:O} {logLevel}: {formatter(state, exception)}";
        if (exception is not null)
            message += Environment.NewLine + exception;

        Console.Error.WriteLine(message);
    }
}
