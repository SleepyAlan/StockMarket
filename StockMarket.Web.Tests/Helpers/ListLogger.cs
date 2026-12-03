using Microsoft.Extensions.Logging;

namespace StockMarket.Web.Tests.Helpers;

/// <summary>An <see cref="ILogger{T}"/> that keeps every entry, so a test can check the level and the attached exception.</summary>
internal sealed class ListLogger<T> : ILogger<T>
{
    private readonly List<LogEntry> _entries = [];

    public IReadOnlyList<LogEntry> Entries => _entries;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        _entries.Add(new LogEntry(logLevel, exception, formatter(state, exception)));
}

internal sealed record LogEntry(LogLevel Level, Exception? Exception, string Message);
