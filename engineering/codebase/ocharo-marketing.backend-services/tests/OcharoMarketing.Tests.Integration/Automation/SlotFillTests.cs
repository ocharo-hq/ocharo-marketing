using System.Text;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Automation.Commands;
using OcharoMarketing.Application.Automation.Enums;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Infrastructure.Automation.CommandHandlers;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Tests.Support.Core;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>Filling slots by two callers, over a changed or withdrawn draft, and drafts made in bulk.</summary>
public sealed class SlotFillTests : IAsyncLifetime
{
    private static readonly PostingSlotModel EveryMorning = new(
        "daily", ChannelType.Telegram, [1, 2, 3, 4, 5, 6, 7], "09:00", true);

    private AutomationHarness _harness = null!;

    public async Task InitializeAsync() => _harness = await AutomationHarness.CreateAsync();
    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task Fill_ShouldPlanEachDraftAndSlotOnce_WhenManyFillAtOnce()
    {
        await using var pass = _harness.NewPass();
        await pass.SetAsync(x => x with { Slots = [EveryMorning] });
        for (var number = 1; number <= 4; number++) await pass.ApprovedDraftAsync($"Draft {number}");

        var reports = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var request = _harness.NewPass();
            return await request.FillAsync();
        }));

        reports.Sum(x => x.Planned.Length).Should().Be(4);
        var plans = await pass.Stores.Posts.GetSchedulesAsync(default);
        plans.Select(x => x.DraftId).Should().HaveCount(4).And.OnlyHaveUniqueItems();
        plans.Select(x => x.ScheduledAt).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Fill_ShouldAnswerBusy_WhenAnotherHoldsTheWorkForLong()
    {
        await using var holder = _harness.NewPass();
        await using var lease = await holder.Stores.Automation.TryAcquireAsync(AutomationWorkType.SlotFill, default);
        await using var request = _harness.NewPass();
        await using var other = await request.Stores.Automation.TryAcquireAsync(
            AutomationWorkType.CatalogueSync, default);

        var refused = await FluentActions.Awaiting(() => request.Automation.FillAsync(14, default))
            .Should().ThrowExactlyAsync<AppException>();
        await lease!.DisposeAsync();
        await lease.DisposeAsync();
        var report = await request.FillAsync();

        other.Should().NotBeNull();
        ErrorStatus.Of(refused.Which).Should().Be(409);
        report.Planned.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Fill_ShouldSkipADraftEditedMeanwhile_AndGiveItsSlotToTheNext(bool isAskedByAPerson)
    {
        await using var pass = _harness.NewPass();
        await pass.SetAsync(x => x with { Slots = [EveryMorning] });
        var edited = await pass.ApprovedDraftAsync("Edited");
        var kept = await pass.ApprovedDraftAsync("Kept");
        var alone = AutomationService.Occurrences(EveryMorning, DateTimeOffset.UtcNow, 14).First();
        // An edit after the fill read its drafts: the document still says approved, the row no longer does.
        await pass.Db.Drafts.Where(x => x.Id == edited.Id)
            .ExecuteUpdateAsync(row => row.SetProperty(x => x.ApprovedRevision, (int?)null));

        var report = isAskedByAPerson
            ? await AskAsync(pass)
            : await pass.FillAsync();

        report.Skipped.Should().ContainSingle().Which.Should().StartWith("Edited (telegram):");
        var plan = report.Planned.Should().ContainSingle().Which;
        (plan.DraftId, plan.ScheduledAt).Should().Be((kept.Id, alone));
    }

    [Fact]
    public async Task Fill_ShouldSkipADraft_WhenTheCatalogueWithdrewItsProduct()
    {
        _harness.Catalogue.Add("nimcha-v01");
        await using var pass = _harness.NewPass();
        await pass.SetAsync(x => x with { Slots = [EveryMorning] });
        await pass.Sync.SyncAsync(default);
        await pass.ApprovedDraftAsync("Withdrawn", "nimcha-v01");
        await pass.Stores.Products.WithdrawAbsentAsync(
            ProductSourceType.Catalogue, [], DateTimeOffset.UtcNow, default);

        var report = await pass.FillAsync();

        report.Planned.Should().BeEmpty();
        report.Skipped.Should().ContainSingle().Which.Should().StartWith("Withdrawn (telegram): the catalogue");
    }

    [Fact]
    public async Task CreateDrafts_ShouldSaveNone_WhenOneProductIsMissing()
    {
        await using var pass = _harness.NewPass();
        _harness.Catalogue.Add("nimcha-v01");
        await pass.Sync.SyncAsync(default);

        var input = Bulk(AutomationHarness.Seed, "nimcha-v01", "gone");
        var refused = await FluentActions.Awaiting(() => pass.Automation.CreateDraftsAsync(input, default))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(404);
        (await pass.Stores.Posts.GetDraftsAsync(default)).Should().BeEmpty();
    }

    [Fact]
    public async Task CreateDrafts_ShouldSaveNone_WhenOneProductIsWithdrawn()
    {
        await using var pass = _harness.NewPass();
        _harness.Catalogue.Add("nimcha-v01");
        await pass.Sync.SyncAsync(default);
        await pass.Stores.Products.WithdrawAbsentAsync(
            ProductSourceType.Catalogue, [], DateTimeOffset.UtcNow, default);

        var refused = await FluentActions
            .Awaiting(() => pass.Automation.CreateDraftsAsync(Bulk(AutomationHarness.Seed, "nimcha-v01"), default))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(409);
        (await pass.Stores.Posts.GetDraftsAsync(default)).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveSettings_ShouldRefuse_WhenAnotherOperatorSavedFirst()
    {
        await using var pass = _harness.NewPass();
        var first = await pass.SetAsync(x => x with { AutoFillDays = 3 });
        await pass.Automation.SaveAsync(first with { AutoFillDays = 4 }, default);

        var refused = await FluentActions
            .Awaiting(() => pass.Automation.SaveAsync(first with { AutoFillDays = 5 }, default))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(409);
        (await pass.Automation.GetAsync(default)).AutoFillDays.Should().Be(4);
    }

    [Theory]
    [InlineData(76, 160)]
    [InlineData(200, 159)]
    public async Task StoryDraft_ShouldCutATitleOverTheLimit_NeverThroughACharacter(int emoji, int expected)
    {
        var title = string.Concat(Enumerable.Repeat("👗", emoji)) + "x";
        var rss = $"<rss><channel><item><title>{title}</title><link>/journal/long/</link></item></channel></rss>";
        await using var pass = _harness.NewPass();
        using var http = new HttpClient(new Feed(rss));
        var blog = new BlogStoryService(
            pass.Stores.Automation,
            pass.Stores.Products,
            pass.Marketing,
            http,
            Options.Create(new MarketingOptions { BlogBaseUrl = "https://blog.test" }));

        var draft = await blog.DraftAsync(
            new StoryDraftInput(
                "https://blog.test/journal/long/", AutomationHarness.Seed, [ChannelType.Telegram], LocaleType.En,
                AutomationHarness.Preset),
            default);

        draft.Title.Should().StartWith("Blog · 👗").And.HaveLength(expected);
        Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(draft.Title)).Should().Be(draft.Title);
        draft.Caption.Should().StartWith(title);
    }

    [Fact]
    public async Task Stories_ShouldNotCallTheBlogUnavailable_WhenTheCallerLeaves()
    {
        await using var pass = _harness.NewPass();
        using var http = new HttpClient(new Feed("<rss/>"));
        var blog = new BlogStoryService(
            pass.Stores.Automation,
            pass.Stores.Products,
            pass.Marketing,
            http,
            Options.Create(new MarketingOptions { BlogBaseUrl = "https://blog.test" }));

        await FluentActions.Awaiting(() => blog.ListAsync(new CancellationToken(true)))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Fill_ShouldKeepOthersWaiting_UntilTheRequestsPlansAreSaved()
    {
        await using var pass = _harness.NewPass();
        await pass.ApprovedDraftAsync("First");
        await pass.ApprovedDraftAsync("Second");
        Task<SlotFillOutcomeModel?>? unattended = null;
        // The fill has let its lease go by now, and its plans are not committed yet.
        await using var request = _harness.NewPass(null, new BeforeCommandInterceptor(
            "UPDATE marketing.write_operations",
            async () =>
            {
                unattended = pass.Automation.TryFillAsync(14, default);
                await Task.WhenAny(unattended, Task.Delay(TimeSpan.FromMilliseconds(300)));
                unattended.IsCompleted.Should().BeFalse("the first fill's plans are not visible yet");
            }));

        await AskAsync(request);

        (await unattended!)!.PlannedIds.Should().BeEmpty();
        (await pass.Stores.Posts.GetSchedulesAsync(default)).Select(x => x.DraftId)
            .Should().HaveCount(2).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Report_ShouldNameTheSkippedPostsAsTheyStand_FromTheirIdsAlone()
    {
        await using var pass = _harness.NewPass();
        await pass.SetAsync(x => x with { Slots = [] });
        var deleted = await pass.ApprovedDraftAsync("Private words");
        await pass.ApprovedDraftAsync("Kept");
        var outcome = await pass.Automation.FillAsync(14, default);
        await pass.Stores.Posts.DeleteDraftAsync(deleted.Id, default);

        var report = await pass.Automation.ReportAsync(outcome, default);

        MarketingJson.Write(outcome).Should().NotContain("Private words");
        report.Planned.Should().BeEmpty();
        report.Skipped.Should().Equal("A deleted post (telegram): no free slot.", "Kept (telegram): no free slot.");
    }

    /// <summary>Fills two weeks as a person's request does: all of it in one transaction.</summary>
    private static async Task<SlotFillReport> AskAsync(AutomationHarness.Pass pass)
    {
        var handler = new PostingSlotsFillCommandHandler(
            pass.Automation, new WriteOperationRepository(pass.Db, TimeProvider.System));
        var command = new PostingSlotsFillCommand { Days = 14, WriteOperation = WriteOperations.New() };
        var result = await handler.HandleAsync(command, default);
        return result.Match(ok => ok.Data, fail => throw new InvalidOperationException(fail.Error.Message));
    }

    private static BulkDraftInput Bulk(params string[] productIds) =>
        new(productIds, LocaleType.Uz, AutomationHarness.Preset, [ChannelType.Telegram], null);

    private sealed class Feed(string rss) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(rss) });
        }
    }
}
