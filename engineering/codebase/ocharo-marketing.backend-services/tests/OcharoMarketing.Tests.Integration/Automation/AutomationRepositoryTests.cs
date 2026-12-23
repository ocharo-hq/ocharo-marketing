using AwesomeAssertions;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Persistence.Automation.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>The settings' revision and the announced stories, each story a row of its own.</summary>
public sealed class AutomationRepositoryTests : IAsyncLifetime
{
    private readonly MarketingDatabase database = new();

    public Task InitializeAsync() => database.InitializeAsync();
    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task SaveSettings_ShouldRefuseAndKeepTheWinner_WhenTheRevisionIsStale()
    {
        await using var first = database.NewContext();
        await using var second = database.NewContext();
        var one = new AutomationRepository(first);
        var two = new AutomationRepository(second);
        var settings = AutomationService.Default();
        (await one.FindSettingsAsync(default)).Should().BeNull();
        await RefusedAsync(() => one.SaveSettingsAsync(settings, 1, default));

        var created = await one.SaveSettingsAsync(settings with { AutoFillDays = 3 }, 0, default);
        await RefusedAsync(() => two.SaveSettingsAsync(settings with { AutoFillDays = 9 }, 0, default));
        var changed = await two.SaveSettingsAsync(created with { AutoFillDays = 4 }, created.Revision, default);
        await RefusedAsync(() => one.SaveSettingsAsync(created with { AutoFillDays = 5 }, created.Revision, default));

        (created.Revision, changed.Revision).Should().Be((1, 2));
        var stored = await one.FindSettingsAsync(default);
        (stored!.Revision, stored.AutoFillDays).Should().Be((2, 4));
    }

    [Fact]
    public async Task SaveSettings_ShouldReplaceAnyRevision_WhenNoneIsExpected()
    {
        await using var db = database.NewContext();
        var repository = new AutomationRepository(db);

        (await repository.SaveSettingsAsync(AutomationService.Default(), null, default)).Revision.Should().Be(1);
        (await repository.SaveSettingsAsync(AutomationService.Default(), null, default)).Revision.Should().Be(2);
    }

    [Fact]
    public async Task AnnounceStory_ShouldKeepEveryStory_WhenTwoAreAnnouncedAtOnce()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(async index =>
        {
            await using var db = database.NewContext();
            await new AutomationRepository(db).AnnounceStoryAsync($"https://blog.test/{index}/", $"d{index}", default);
        }));

        await using var check = database.NewContext();
        var repository = new AutomationRepository(check);
        await repository.AnnounceStoryAsync("https://blog.test/0/", "newer", default);
        var announced = await repository.GetAnnouncedStoriesAsync(default);
        announced.Should().HaveCount(8);
        announced["https://blog.test/0/"].Should().Be("newer");
    }

    private static async Task RefusedAsync(Func<Task> save) =>
        ErrorStatus.Of((await FluentActions.Awaiting(save).Should().ThrowExactlyAsync<AppException>()).Which)
            .Should().Be(409);
}
