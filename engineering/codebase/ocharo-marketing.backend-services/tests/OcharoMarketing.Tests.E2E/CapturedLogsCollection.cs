using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace OcharoMarketing.Tests.E2E;

/// <summary>Runs the tests that read <see cref="CapturedLogs"/> on their own, after the parallel ones.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CapturedLogsCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Captured logs";
}
