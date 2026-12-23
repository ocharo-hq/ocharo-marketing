using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Tests.E2E.Posts;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Operations;

/// <summary>The reads the desk opens with and waits on.</summary>
public sealed class WorkspaceRoutesTests
{
    private const string Root = "/api/marketing";

    [Fact]
    public async Task Workspace_ShouldKeepItsShapeAndCountEverything()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Viewer);
        using var owner = await host.SignedInAsync(Owner);
        await PostHost.PlanAsync(owner, await PostHost.SaveAsync(owner, "Caption"));

        var workspace = await client.GetFromJsonAsync<JsonElement>($"{Root}/workspace");

        foreach (var (list, count) in new[]
            { ("products", 1), ("assets", 1), ("drafts", 1), ("schedules", 1), ("generationJobs", 0),
                ("publicationOperations", 0) })
        {
            workspace.GetProperty(list).GetArrayLength().Should().Be(count, list);
            workspace.GetProperty("totals").GetProperty(list).GetInt32().Should().Be(count, list);
        }

        // Nothing was cut, so no bound is named.
        workspace.GetProperty("coverage").EnumerateObject().Should().BeEmpty();
        workspace.GetProperty("metrics").GetArrayLength().Should().Be(4);
        workspace.GetProperty("presets").GetArrayLength().Should().BePositive();
        workspace.TryGetProperty("deliverySettings", out _).Should().BeTrue();
        workspace.GetProperty("brand").GetProperty("name").GetString().Should().Be("Ocharo");
    }

    [Fact]
    public async Task Workspace_ShouldSayHowFarBackItsListsAreComplete_WhenTheyAreCut()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);
        var draft = await PostHost.SaveAsync(client, "Caption");
        await PostHost.PlanAsync(client, draft, days: 1);
        var id = draft.GetProperty("id").GetString()!;
        // Another 300 posts, one a minute after the first, and another 400 plans of it, one an hour after its first.
        await using (var connection = new NpgsqlConnection(host.Host.ConnectionString))
        {
            await connection.OpenAsync();
            await using var copies = new NpgsqlCommand(
                """
                INSERT INTO marketing.drafts (id, revision, json, updated_at)
                SELECT 'copy-' || n, 1, json || jsonb_build_object(
                    'id', 'copy-' || n, 'updatedAt', updated_at + n * interval '1 minute'),
                    updated_at + n * interval '1 minute'
                FROM marketing.drafts, generate_series(1, 300) AS n WHERE id = $1;
                """, connection);
            copies.Parameters.Add(new NpgsqlParameter { Value = id });
            await copies.ExecuteNonQueryAsync();
            await using var plans = new NpgsqlCommand(
                """
                INSERT INTO marketing.schedules (id, draft_id, draft_revision, channel, scheduled_at, status, json)
                SELECT 'plan-' || n, draft_id, draft_revision, channel, scheduled_at + n * interval '1 hour', status,
                    json || jsonb_build_object('id', 'plan-' || n, 'scheduledAt', scheduled_at + n * interval '1 hour')
                FROM marketing.schedules, generate_series(1, 400) AS n WHERE draft_id = $1;
                """, connection);
            plans.Parameters.Add(new NpgsqlParameter { Value = id });
            await plans.ExecuteNonQueryAsync();
        }

        var workspace = await client.GetFromJsonAsync<JsonElement>($"{Root}/workspace");

        var coverage = workspace.GetProperty("coverage");
        var drafts = workspace.GetProperty("drafts").EnumerateArray().ToArray();
        var listed = workspace.GetProperty("schedules").EnumerateArray().ToArray();
        // The planned post stays in the list, though it is older than the bound.
        (drafts.Length, listed.Length).Should().Be((301, 400));
        coverage.GetProperty("draftsUpdatedAfter").GetDateTimeOffset()
            .Should().Be(Instant(drafts.Single(x => x.GetProperty("id").GetString() == "copy-1"), "updatedAt"));
        coverage.GetProperty("schedulesAfter").GetDateTimeOffset()
            .Should().Be(Instant(listed.Single(x => x.GetProperty("id").GetString() == "plan-1"), "scheduledAt"));
        var totals = workspace.GetProperty("totals");
        (totals.GetProperty("drafts").GetInt32(), totals.GetProperty("schedules").GetInt32()).Should().Be((301, 401));
    }

    [Fact]
    public async Task PendingJobs_ShouldListOnlyWhatHasNotFinished()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Viewer);
        (await client.GetFromJsonAsync<JsonElement>($"{Root}/workspace/pending-jobs")).GetArrayLength().Should().Be(0);
        await using (var scope = host.Host.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IGenerationJobRepository>().EnqueueAsync(
                new GenerationJobModel("job", GenerationJobType.Card, "local", "Title", "nimcha",
                    GenerationJobStatus.Queued, DateTimeOffset.UtcNow, [], null),
                "{}", null, default);

        var pending = await client.GetFromJsonAsync<JsonElement>($"{Root}/workspace/pending-jobs");

        var job = pending.EnumerateArray().Should().ContainSingle().Which;
        job.EnumerateObject().Select(x => x.Name).Should().BeEquivalentTo("id", "kind", "status", "createdAt");
        (job.GetProperty("kind").GetString(), job.GetProperty("status").GetString()).Should().Be(("card", "queued"));
    }

    [Fact]
    public async Task Metrics_ShouldAnswerAnEmptyList_WhenNothingWentOut()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Viewer);

        (await client.GetFromJsonAsync<JsonElement>($"{Root}/operations/metrics")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Products_ShouldBePaged()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Viewer);

        var page = await client.GetFromJsonAsync<JsonElement>($"{Root}/products?searchText=vest&isWithdrawn=false");

        page.GetProperty("totalCount").GetInt32().Should().Be(1);
        page.GetProperty("items")[0].GetProperty("id").GetString().Should().Be("nimcha");
    }

    private static DateTimeOffset Instant(JsonElement record, string name) =>
        record.GetProperty(name).GetDateTimeOffset();
}
