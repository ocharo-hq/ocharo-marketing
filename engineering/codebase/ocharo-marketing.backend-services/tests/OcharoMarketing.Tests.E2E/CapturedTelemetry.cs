using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;

namespace OcharoMarketing.Tests.E2E;

/// <summary>Keeps every span and log event of one host, so a test can prove a private text is in none.</summary>
/// <remarks>A test that reads it joins <see cref="CapturedLogsCollection"/>, as one of <see cref="CapturedLogs"/>
/// does.</remarks>
internal sealed class CapturedTelemetry : ILogEventSink, IDisposable
{
    private static readonly string[] Quieted =
        ["Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "System.Net.Http.HttpClient"];

    private readonly ConcurrentQueue<string> lines = new();
    private readonly ConcurrentQueue<string> spans = new();
    private readonly ActivityListener listener;

    public CapturedTelemetry()
    {
        listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => spans.Enqueue(string.Join(' ',
            [
                activity.DisplayName, activity.StatusDescription,
                .. activity.TagObjects.Select(tag => tag.Value), .. activity.Baggage.Select(item => item.Value),
                .. activity.Events.SelectMany(item => item.Tags).Select(tag => tag.Value),
            ])),
        };
        ActivitySource.AddActivityListener(listener);
    }

    /// <summary>Gets the logged events, each with its message, values and exception.</summary>
    public IReadOnlyCollection<string> Lines => lines.ToArray();

    /// <summary>Gets the spans, each with its name and values.</summary>
    public IReadOnlyCollection<string> Spans => spans.ToArray();

    /// <summary>Makes a host log everything, here.</summary>
    /// <param name="builder">The host.</param>
    public void Attach(IWebHostBuilder builder)
    {
        builder.UseSetting("Serilog:MinimumLevel:Default", "Verbose");
        foreach (var source in Quieted)
            builder.UseSetting($"Serilog:MinimumLevel:Override:{source}", "Verbose");
        builder.ConfigureServices(services => services.AddSingleton<ILogEventSink>(this));
    }

    /// <inheritdoc />
    public void Emit(LogEvent logEvent) => lines.Enqueue(
        logEvent.RenderMessage() + " " + string.Join(' ', logEvent.Properties.Values) + " " + logEvent.Exception);

    /// <inheritdoc />
    public void Dispose() => listener.Dispose();
}
