using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace OcharoMarketing.Tests.E2E;

/// <summary>Keeps every warning the host logs, so a test can count the startup warnings.</summary>
/// <remarks>A test that reads it joins <see cref="CapturedLogsCollection"/>: the logger is process-wide.</remarks>
internal sealed class CapturedLogs : ILogEventSink
{
    private readonly ConcurrentQueue<string> warnings = new();

    public IReadOnlyCollection<string> Warnings => warnings.ToArray();

    public void Emit(LogEvent logEvent)
    {
        if (logEvent.Level == LogEventLevel.Warning) warnings.Enqueue(logEvent.RenderMessage());
    }
}
