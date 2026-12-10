using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace StockMarket.Infrastructure.Tests.Helpers;

/// <summary>One log call, with its message rendered the way a sink would show it.</summary>
public sealed record RecordedLog(LogLevel Level, string Message, Exception? Exception);

/// <summary>Keeps every log call, so tests can check what an operator would see. Safe to use from any thread.</summary>
public sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<RecordedLog> _entries = new();

    public IReadOnlyCollection<RecordedLog> Entries => _entries;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        _entries.Enqueue(new RecordedLog(logLevel, formatter(state, exception), exception));
}
