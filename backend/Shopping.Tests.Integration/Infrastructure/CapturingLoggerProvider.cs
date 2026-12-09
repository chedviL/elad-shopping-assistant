using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Shopping.Tests.Integration.Infrastructure;

/// <summary>Records every log entry together with its active scopes, so tests can assert on real log output.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public ConcurrentQueue<CapturedLog> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose() { }

    private sealed class Logger(CapturingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var scopes = new List<object?>();
            owner._scopes.ForEachScope((scope, list) => list.Add(scope), scopes);
            owner.Entries.Enqueue(new CapturedLog(category, formatter(state, exception), scopes));
        }
    }
}

public sealed record CapturedLog(string Category, string Message, IReadOnlyList<object?> Scopes)
{
    /// <summary>The CorrelationId carried by any active scope as a structured key/value pair.</summary>
    public string? CorrelationId => Scopes
        .OfType<IEnumerable<KeyValuePair<string, object?>>>()
        .SelectMany(kv => kv)
        .Where(kv => kv.Key == "CorrelationId")
        .Select(kv => kv.Value?.ToString())
        .FirstOrDefault();
}
