using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace Selur.McpGateway.Gateway.Integration.Tests;

internal sealed class LogCapture : ILoggerProvider, ILogger
{
    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => _entries.Enqueue(formatter(state, exception) + exception);

    public void Dispose()
    {
    }

    internal string Entries => string.Join(Environment.NewLine, _entries);

    private readonly ConcurrentQueue<string> _entries = new();
}
