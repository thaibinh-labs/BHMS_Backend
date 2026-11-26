using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Web.FunctionalTests.Support;

internal sealed class CollectingLogProvider(CollectingLogSink sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new CollectingLogger(categoryName, sink);

    public void Dispose() { }

    private sealed class CollectingLogger(string categoryName, CollectingLogSink sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            var properties = state is IEnumerable<KeyValuePair<string, object?>> values
                ? values.ToDictionary(value => value.Key, value => value.Value)
                : new Dictionary<string, object?>();

            sink.Add(
                new CollectedLogEntry(
                    categoryName,
                    logLevel,
                    eventId,
                    formatter(state, exception),
                    exception,
                    properties
                )
            );
        }
    }
}

internal sealed class CollectingLogSink
{
    private readonly ConcurrentQueue<CollectedLogEntry> _entries = new();

    internal IReadOnlyCollection<CollectedLogEntry> Entries => _entries.ToArray();

    internal void Add(CollectedLogEntry entry) => _entries.Enqueue(entry);

    internal void Clear()
    {
        while (_entries.TryDequeue(out _)) { }
    }
}

internal sealed record CollectedLogEntry(
    string Category,
    LogLevel Level,
    EventId EventId,
    string Message,
    Exception? Exception,
    IReadOnlyDictionary<string, object?> Properties
);
