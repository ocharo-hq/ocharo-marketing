using AwesomeAssertions;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Posts;

/// <summary>One live plan per draft revision, channel and time.</summary>
public sealed class ScheduleSlotTests : IAsyncLifetime
{
    private static readonly DateTimeOffset At = new(2026, 12, 24, 14, 0, 0, TimeSpan.Zero);
    private readonly MarketingDatabase database = new();

    public Task InitializeAsync() => database.InitializeAsync();
    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Schedule_ShouldConflict_WhenALivePlanHoldsTheSlot()
    {
        await using var db = database.NewContext();
        var posts = new PostRepository(db);
        await posts.SaveDraftAsync(new DraftModel("draft-1", "Nimcha", "nimcha", "t02-bone", LocaleType.Uz, "Caption",
            [ChannelType.Telegram], [], 1, null, DraftStatus.Draft, At, At), null, default);
        await posts.ApproveDraftAsync("draft-1", 1, default);
        await posts.ScheduleAsync(Plan("first", ChannelType.Telegram, At), default);

        var refused = (await FluentActions
            .Awaiting(() => posts.ScheduleAsync(Plan("repeat", ChannelType.Telegram, At), default))
            .Should().ThrowExactlyAsync<AppException>()).Which;
        await posts.ScheduleAsync(Plan("other-channel", ChannelType.X, At), default);
        await posts.ScheduleAsync(Plan("other-time", ChannelType.Telegram, At.AddHours(1)), default);
        await posts.CancelScheduleAsync("first", At, default);
        await posts.ScheduleAsync(Plan("replacement", ChannelType.Telegram, At), default);

        ErrorStatus.Of(refused).Should().Be(409);
        (await posts.GetSchedulesAsync(default)).Select(plan => plan.Id)
            .Should().BeEquivalentTo("first", "other-channel", "other-time", "replacement");
    }

    private static ScheduleModel Plan(string id, ChannelType channel, DateTimeOffset at) =>
        new(id, "draft-1", 1, channel, at, ScheduleStatus.Planned, null, null, "Nimcha");
}
