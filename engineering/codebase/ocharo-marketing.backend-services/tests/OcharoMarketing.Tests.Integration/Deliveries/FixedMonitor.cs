using Microsoft.Extensions.Options;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>An options monitor over one value a test may replace.</summary>
internal sealed class FixedMonitor<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue { get; set; } = value;

    public T Get(string? name) => CurrentValue;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}
