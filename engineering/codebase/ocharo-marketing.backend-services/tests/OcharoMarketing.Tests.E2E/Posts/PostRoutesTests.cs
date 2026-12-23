using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Posts;

/// <summary>The routes of posts and plans over HTTP: limits in the answer, lists, moves, archive and copies.</summary>
public sealed class PostRoutesTests
{
    private const string Drafts = "/api/marketing/drafts";
    private const string Schedules = "/api/marketing/schedules";

    [Fact]
    public async Task SaveScheduleAndRead_ShouldListTheBrokenLimits_AndNeverStoreThem()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);

        var draft = await PostHost.SaveAsync(client, new string('a', 1100), "telegram", "instagram");
        var plan = await PostHost.PlanAsync(client, draft);
        var read = await client.GetFromJsonAsync<JsonElement>($"{Drafts}/{draft.GetProperty("id").GetString()}");
        var listed = await client.GetFromJsonAsync<JsonElement>(Drafts);

        foreach (var answer in new[] { draft, plan, read })
        {
            var breach = answer.GetProperty("limitBreaches").EnumerateArray().Should().ContainSingle().Which;
            breach.GetProperty("channel").GetString().Should().Be("telegram");
            breach.GetProperty("limit").GetString().Should().Be("text-length");
            breach.GetProperty("maximum").GetInt32().Should().Be(1024);
            breach.GetProperty("actual").GetInt32().Should().Be(1100);
        }

        listed.GetProperty("items")[0].TryGetProperty("limitBreaches", out _).Should().BeFalse();
        (await PostHost.SaveAsync(client, "Fits")).GetProperty("limitBreaches").GetArrayLength().Should().Be(0);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task Schedule_ShouldNotSayThatDeliveryIsOff_WhateverTheConfiguration(string isLive)
    {
        await using var host = await PostHost.CreateAsync(("Marketing:EnableLivePublishing", isLive));
        using var client = await host.SignedInAsync(Owner);

        var plan = await PostHost.PlanAsync(client, await PostHost.SaveAsync(client, "Caption"));

        plan.GetProperty("message").GetString().Should().Be(
            "Saved as a plan. Nothing goes out until it is queued; export the approved revision to post it by hand.");
    }

    [Fact]
    public async Task Schedule_ShouldAnswerOnePlanAsTheListShowsIt_ToEveryMember()
    {
        await using var host = await PostHost.CreateAsync();
        using var owner = await host.SignedInAsync(Owner);
        using var viewer = await host.SignedInAsync(Viewer);
        using var outsider = await host.SignedInAsync(Outsider);
        using var anonymous = host.Host.Client();
        var plan = await PostHost.PlanAsync(owner, await PostHost.SaveAsync(owner, "Caption"));
        var route = $"{Schedules}/{plan.GetProperty("id").GetString()}";

        var one = await PostHost.ReadAsync(await viewer.GetAsync(route));
        var page = await viewer.GetFromJsonAsync<JsonElement>(Schedules);

        one.GetRawText().Should().Be(page.GetProperty("items")[0].GetRawText());
        one.GetProperty("draftTitle").GetString().Should().Be("Nimcha");
        var missing = await PostHost.ReadAsync(await viewer.GetAsync($"{Schedules}/unknown"), HttpStatusCode.NotFound);
        missing.GetProperty("detail").GetString().Should().Be("Plan not found.");
        // One installation serves one organization: another's member is refused before any plan is read.
        foreach (var address in new[] { route, $"{Schedules}/unknown" })
        {
            (await outsider.GetAsync(address)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await anonymous.GetAsync(address)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task Move_ShouldNeedTheApprover_ThenMoveThePlan()
    {
        await using var host = await PostHost.CreateAsync();
        using var owner = await host.SignedInAsync(Owner);
        using var editor = await host.SignedInAsync(Editor);
        var plan = await PostHost.PlanAsync(owner, await PostHost.SaveAsync(owner, "Caption"));
        var route = $"{Schedules}/{plan.GetProperty("id").GetString()}/move";
        var seen = plan.GetProperty("scheduledAt").GetDateTimeOffset();
        var at = new DateTimeOffset(2030, 1, 2, 9, 30, 0, TimeSpan.FromHours(5));
        var move = new { expectedScheduledAt = seen, scheduledAt = at };

        var refused = await PostHost.ReadAsync(
            await editor.PostAsJsonAsync(route, move), HttpStatusCode.Forbidden);
        var moved = await PostHost.ReadAsync(await owner.PostAsJsonAsync(route, move));
        var page = await owner.GetFromJsonAsync<JsonElement>(
            $"{Schedules}?status=planned&channel=telegram&from=2030-01-01T00:00:00Z&to=2030-02-01T00:00:00Z");

        refused.GetProperty("code").GetString().Should().Be("approval_permission_required");
        moved.GetProperty("scheduledAt").GetDateTimeOffset().Should().Be(at);
        page.GetProperty("totalCount").GetInt32().Should().Be(1);
        page.GetProperty("items")[0].GetProperty("draftTitle").GetString().Should().Be("Nimcha");
    }

    [Theory]
    [InlineData("move")]
    [InlineData("cancel")]
    public async Task Plan_ShouldStayWhereAColleagueMovedIt_WhenThePersonSawAnotherTime(string action)
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);
        var plan = await PostHost.PlanAsync(client, await PostHost.SaveAsync(client, "Caption"));
        var route = $"{Schedules}/{plan.GetProperty("id").GetString()}";
        var seen = plan.GetProperty("scheduledAt").GetDateTimeOffset();
        var (theirs, ours) = (seen.AddDays(1), seen.AddDays(2));
        await PostHost.ReadAsync(await client.PostAsJsonAsync(
            $"{route}/move", new { expectedScheduledAt = seen, scheduledAt = theirs }));

        var refused = await PostHost.ReadAsync(
            await client.PostAsJsonAsync($"{route}/{action}", new { expectedScheduledAt = seen, scheduledAt = ours }),
            HttpStatusCode.Conflict);
        var kept = await PostHost.ReadAsync(await client.GetAsync(route));

        refused.GetProperty("reason").GetString().Should().Be("schedule_changed");
        refused.GetProperty("scheduledAt").GetDateTimeOffset().Should().Be(theirs);
        kept.GetProperty("scheduledAt").GetDateTimeOffset().Should().Be(theirs);
        kept.GetProperty("status").GetString().Should().Be("planned");
        await PostHost.ReadAsync(
            await client.PostAsJsonAsync($"{route}/{action}", new { scheduledAt = ours }), HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("move")]
    [InlineData("cancel")]
    public async Task Plan_ShouldAnswerTheSame_WhenTheRequestIsSentAgain(string action)
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);
        var plan = await PostHost.PlanAsync(client, await PostHost.SaveAsync(client, "Caption"));
        var route = $"{Schedules}/{plan.GetProperty("id").GetString()}/{action}";
        var seen = plan.GetProperty("scheduledAt").GetDateTimeOffset();
        var body = new { expectedScheduledAt = seen, scheduledAt = seen.AddDays(1) };

        var first = await PostHost.ReadAsync(await client.PostAsJsonAsync(route, body));
        var second = await PostHost.ReadAsync(await client.PostAsJsonAsync(route, body));

        second.GetRawText().Should().Be(first.GetRawText());
    }

    [Fact]
    public async Task Draft_ShouldBeCopiedArchivedAndDeleted_OverItsRoutes()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);
        var draft = await PostHost.SaveAsync(client, "Caption");
        var route = $"{Drafts}/{draft.GetProperty("id").GetString()}";

        var copy = await PostHost.ReadAsync(
            await client.PostAsJsonAsync($"{route}/duplicate", new { operationId = Guid.NewGuid() }));
        var archived = await PostHost.ReadAsync(await client.PostAsync($"{route}/archive", null));
        var list = await client.GetFromJsonAsync<JsonElement>($"{Drafts}?isArchived=true&pageSize=5");
        var restored = await PostHost.ReadAsync(await client.PostAsync($"{route}/restore", null));
        using var deleted = await client.DeleteAsync(route);

        copy.GetProperty("title").GetString().Should().Be("Copy of Nimcha");
        archived.TryGetProperty("archivedAt", out _).Should().BeTrue();
        list.GetProperty("items")[0].GetProperty("id").GetString().Should().Be(draft.GetProperty("id").GetString());
        (list.GetProperty("pageNumber").GetInt32(), list.GetProperty("pageSize").GetInt32()).Should().Be((1, 5));
        restored.TryGetProperty("archivedAt", out _).Should().BeFalse();
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await PostHost.ReadAsync(await client.GetAsync(route), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_ShouldRemoveTheLocalExport_SoAnImportedPostOfTheSameIdStartsClean()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);
        var draft = await PostHost.SaveAsync(client, "Caption");
        var id = draft.GetProperty("id").GetString();
        await PostHost.ReadAsync(
            await client.PostAsJsonAsync($"{Drafts}/{id}/approve", new { expectedRevision = 1 }));
        using var export = await client.GetAsync($"{Drafts}/{id}/export");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        var folder = Path.Combine(host.Host.Root, "blobs", "exports", id!);
        Directory.GetFiles(folder).Should().NotBeEmpty();

        using var deleted = await client.DeleteAsync($"{Drafts}/{id}");

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (Directory.Exists(folder) ? Directory.GetFiles(folder) : []).Should().BeEmpty();
    }
}
