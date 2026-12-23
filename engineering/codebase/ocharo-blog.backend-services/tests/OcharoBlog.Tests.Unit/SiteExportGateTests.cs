using Microsoft.Extensions.Time.Testing;
using OcharoBlog.Application.Blog.Site;

namespace OcharoBlog.Tests.Unit;

public sealed class SiteExportGateTests
{
    [Fact]
    public async Task RunAsync_ShouldRefuseTheSecondExport_WhenTheFirstOutlastsItsPatience()
    {
        var clock = new FakeTimeProvider();
        var gate = new SiteExportGate(clock);
        var building = new TaskCompletionSource<Result<Stream>>();
        var first = gate.RunAsync(() => building.Task, CancellationToken.None);

        var second = gate.RunAsync(() => throw new InvalidOperationException("Ran beside."), CancellationToken.None);
        clock.Advance(SiteExportGate.Patience);
        var refusal = Refusals.Of(await second);
        building.SetResult(Archive());
        await first;
        var third = await gate.RunAsync(() => Task.FromResult(Archive()), CancellationToken.None);

        Refusals.Status(refusal).Should().Be(429);
        refusal.Message.Should().Be("Another export is being built. Try again in a minute.");
        third.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_ShouldLetTheNextExportIn_WhenOneFails()
    {
        var gate = new SiteExportGate(new FakeTimeProvider());

        await FluentActions
            .Awaiting(() => gate.RunAsync(() => throw new IOException("No room."), CancellationToken.None))
            .Should()
            .ThrowAsync<IOException>();
        var next = await gate.RunAsync(() => Task.FromResult(Archive()), CancellationToken.None);

        next.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenTheCallerLeavesTheQueue()
    {
        var gate = new SiteExportGate(new FakeTimeProvider());
        var building = new TaskCompletionSource<Result<Stream>>();
        var first = gate.RunAsync(() => building.Task, CancellationToken.None);
        using var left = new CancellationTokenSource();

        var second = gate.RunAsync(() => Task.FromResult(Archive()), left.Token);
        await left.CancelAsync();

        await FluentActions.Awaiting(() => second).Should().ThrowAsync<OperationCanceledException>();
        building.SetResult(Archive());
        await first;
    }

    private static Result<Stream> Archive()
    {
        return Result<Stream>.Ok(new MemoryStream());
    }
}
