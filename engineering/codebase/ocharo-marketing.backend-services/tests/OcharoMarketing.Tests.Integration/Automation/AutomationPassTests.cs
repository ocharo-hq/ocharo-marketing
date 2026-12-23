using System.Net;
using AwesomeAssertions;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>Unattended passes that meet many new products, bad ones and failures, and two callers at once.</summary>
public sealed class AutomationPassTests : IAsyncLifetime
{
    private static readonly PostingSlotModel EveryMorning = new(
        "daily", ChannelType.Telegram, [1, 2, 3, 4, 5, 6, 7], "09:00", true);

    private AutomationHarness _harness = null!;

    public async Task InitializeAsync() => _harness = await AutomationHarness.CreateAsync();
    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task Pass_ShouldDraftEveryNewProductOverPasses_WhenASyncFindsManyMoreThanAPage()
    {
        for (var number = 1; number <= 130; number++) _harness.Catalogue.Add($"p{number:000}");
        await SetAsync(x => x with { DraftNewCatalogueProducts = true });

        await using (var request = _harness.NewPass())
        {
            var report = await request.Runner.SyncCatalogueAsync(default);
            report.Created.Should().Be(130);
            report.DraftIds.Should().HaveCount(60);
        }
        var waiting = await StatusAsync();
        await PassAsync();
        await PassAsync();
        var ran = await PassAsync();

        waiting.LastSyncAt.Should().NotBeNull();
        waiting.PendingDraftProductIds.Should().HaveCount(70);
        ran.Should().BeFalse();
        var status = await StatusAsync();
        status.PendingDraftProductIds.Should().BeEmpty();
        status.LastSync!.DraftIds.Should().HaveCount(130).And.OnlyHaveUniqueItems();
        (await DraftsAsync()).Select(x => x.ProductId).Should().HaveCount(130).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Pass_ShouldNameAProductItCannotDraft_AndDraftTheRest()
    {
        foreach (var id in (string[])["first-v01", "bad-v01", "last-v01"]) _harness.Catalogue.Add(id);
        _harness.Catalogue.Products[1]["description"] = new string('d', 10_001);
        await SetAsync(x => x with
        {
            DraftNewCatalogueProducts = true,
            CaptionTemplates = new Dictionary<string, string> { ["uz"] = "{name}\n{description}" },
        });
        _harness.Catalogue.Products[1]["locales"]!["uz"]!["description"] = new string('d', 10_001);

        await using var request = _harness.NewPass();
        var report = await request.Runner.SyncCatalogueAsync(default);

        report.DraftIds.Should().HaveCount(2);
        report.Warnings.Should().ContainSingle().Which.Should().StartWith("bad-v01: not drafted.");
        (await StatusAsync()).PendingDraftProductIds.Should().BeEmpty();
        (await DraftsAsync()).Select(x => x.ProductId).Should().BeEquivalentTo("first-v01", "last-v01");
    }

    [Fact]
    public async Task Pass_ShouldForgetTheWaitingProducts_WhenDraftingIsTurnedOff()
    {
        for (var number = 1; number <= 61; number++) _harness.Catalogue.Add($"p{number:000}");
        var settings = await SetAsync(x => x with { DraftNewCatalogueProducts = true });
        await using (var request = _harness.NewPass()) await request.Runner.SyncCatalogueAsync(default);

        await using (var request = _harness.NewPass())
            await request.Automation.SaveAsync(settings with { DraftNewCatalogueProducts = false }, default);
        await PassAsync();

        (await StatusAsync()).PendingDraftProductIds.Should().BeEmpty();
        (await DraftsAsync()).Should().HaveCount(60);
    }

    [Fact]
    public async Task Pass_ShouldStillDraftTheNewProducts_WhenTheSyncWasStoppedPartway()
    {
        foreach (var id in (string[])["first-v01", "second-v01"]) _harness.Catalogue.Add(id);
        await SetAsync(x => x with { DraftNewCatalogueProducts = true });
        using var stopping = new CancellationTokenSource();
        _harness.Catalogue.Override = path =>
        {
            if (_harness.Catalogue.Downloads.Count == 2) stopping.Cancel();
            stopping.Token.ThrowIfCancellationRequested();
            return Task.FromResult<HttpResponseMessage?>(null);
        };

        await using (var request = _harness.NewPass())
            await FluentActions.Awaiting(() => request.Runner.SyncCatalogueAsync(stopping.Token))
                .Should().ThrowAsync<OperationCanceledException>();
        _harness.Catalogue.Override = null;
        await PassAsync();

        (await DraftsAsync()).Should().ContainSingle().Which.ProductId.Should().Be("first-v01");
    }

    [Fact]
    public async Task Pass_ShouldRecordTheFailureAndStillPlan_WhenTheSyncFailsUnexpectedly()
    {
        await SetAsync(x => x with { AutoSyncHours = 1, AutoFillDays = 7, Slots = [EveryMorning] });
        await using (var request = _harness.NewPass()) await request.ApprovedDraftAsync("Waiting");
        _harness.Catalogue.Override = _ => throw new NotSupportedException("a defect");

        await PassAsync();

        var status = await StatusAsync();
        status.LastError.Should().Be("An unexpected error stopped it; see the logs.");
        (status.LastSyncAt, status.LastErrorAt).Should().Match<(DateTimeOffset?, DateTimeOffset?)>(
            x => x.Item1 != null && x.Item2 != null);
        status.LastFillPlanned.Should().Be(1);
    }

    [Fact]
    public async Task Pass_ShouldRecordNoFailure_WhenTheHostStops()
    {
        await SetAsync(x => x with { AutoSyncHours = 1 });
        using var stopping = new CancellationTokenSource();
        _harness.Catalogue.Override = async _ =>
        {
            await stopping.CancelAsync();
            throw new TaskCanceledException();
        };

        await using (var pass = _harness.NewPass())
            await FluentActions.Awaiting(() => pass.Runner.RunScheduledAsync(stopping.Token))
                .Should().ThrowAsync<OperationCanceledException>();

        var status = await StatusAsync();
        (status.LastError, status.LastSyncAt).Should().Be((null, null));
    }

    [Fact]
    public async Task Status_ShouldKeepEveryUpdate_WhenManyAreWrittenAtOnce()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(async number =>
        {
            await using var pass = _harness.NewPass();
            await pass.Stores.Automation.UpdateRunAsync(
                run => run with { PendingDraftProductIds = [.. run.PendingDraftProductIds, $"p{number}"] }, default);
        }));

        (await StatusAsync()).PendingDraftProductIds.Should().HaveCount(8);
    }

    [Fact]
    public async Task Sync_ShouldCreateEachProductAndDraftOnce_WhenTwoRunAtOnce()
    {
        for (var number = 1; number <= 5; number++) _harness.Catalogue.Add($"p{number}");
        await SetAsync(x => x with { DraftNewCatalogueProducts = true });

        var reports = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var request = _harness.NewPass();
            return await request.Runner.SyncCatalogueAsync(default);
        }));

        reports.Sum(x => x.Created).Should().Be(5);
        reports.Should().AllSatisfy(x => x.Warnings.Should().BeEmpty());
        (await DraftsAsync()).Should().HaveCount(5);
    }

    private Task<AutomationSettingsModel> SetAsync(Func<AutomationSettingsModel, AutomationSettingsModel> change) =>
        InPassAsync(pass => pass.SetAsync(change));

    private Task<bool> PassAsync() => InPassAsync(pass => pass.Runner.RunDueAsync(default));

    private Task<AutomationRunModel> StatusAsync() => InPassAsync(pass => pass.Runner.StatusAsync(default));

    private Task<IReadOnlyList<DraftModel>> DraftsAsync() =>
        InPassAsync(pass => pass.Stores.Posts.GetDraftsAsync(default));

    private async Task<T> InPassAsync<T>(Func<AutomationHarness.Pass, Task<T>> work)
    {
        await using var pass = _harness.NewPass();
        return await work(pass);
    }
}
