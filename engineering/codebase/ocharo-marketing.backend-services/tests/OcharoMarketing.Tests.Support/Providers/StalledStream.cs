namespace OcharoMarketing.Tests.Support.Providers;

/// <summary>Holds a body that never sends a byte: a read ends only when its token does.</summary>
internal sealed class StalledStream : MemoryStream
{
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return 0;
    }
}
