using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace Restaurant.Sync.Tests;

/// <summary>
/// Test host'unun yazdığı günlük satırlarını bellekte toplar; yalnız günlüğe yazılan bir davranışı
/// (ör. replay'de eksiye düşüş uyarısı, spec 0003 CB-5) testle kanıtlamak için.
/// </summary>
public sealed class CapturedLogs
{
    private readonly ConcurrentQueue<(LogLevel Level, string Category, string Message)> _entries = new();

    public IReadOnlyCollection<(LogLevel Level, string Category, string Message)> Entries => _entries.ToArray();

    internal void Add(LogLevel level, string category, string message) => _entries.Enqueue((level, category, message));
}

public sealed class CapturingLoggerProvider(CapturedLogs logs) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(logs, categoryName);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(CapturedLogs logs, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                logs.Add(logLevel, category, formatter(state, exception));
            }
        }
    }
}
