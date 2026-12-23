namespace OcharoMarketing.Tests.Support.Providers;

/// <summary>Holds a body that sends its first bytes and then nothing: a read ends only when its token does.</summary>
internal sealed class StalledStream(byte[]? first = null) : MemoryStream(first ?? [], false)
{
    public override bool CanSeek => false;

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        if (Position < Length) return Read(buffer.Span);
        await Task.Delay(Timeout.Infinite, ct);
        return 0;
    }
}
