using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Npgsql;
using OcharoMarketing.Tests.E2E.Posts;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Deliveries;

/// <summary>Queueing names the time the person saw, and queues nothing for a plan that stands elsewhere.</summary>
public sealed class PublicationQueueRouteTests
{
    private const string Schedules = "/api/marketing/schedules";

    [Fact]
    public async Task Queue_ShouldAnswerThePlansPresentTime_WhenAColleagueMovedIt()
    {
        await using var host = await PostHost.CreateAsync();
        using var person = await host.SignedInAsync(Owner);
        using var colleague = await host.SignedInAsync(Member);
        var plan = await PostHost.PlanAsync(person, await PostHost.SaveAsync(person, "Caption"));
        var route = $"{Schedules}/{plan.GetProperty("id").GetString()}";
        var seen = plan.GetProperty("scheduledAt").GetDateTimeOffset();
        await PostHost.ReadAsync(await colleague.PostAsJsonAsync(
            $"{route}/move", new { expectedScheduledAt = seen, scheduledAt = DateTimeOffset.UtcNow.AddMinutes(2) }));
        var stands = (await PostHost.ReadAsync(await person.GetAsync(route))).GetProperty("scheduledAt").GetString();

        var refused = await QueueAsync(person, route, seen, HttpStatusCode.Conflict);

        refused.GetProperty("reason").GetString().Should().Be("schedule_changed");
        refused.GetProperty("scheduledAt").GetString().Should().Be(stands);
        (await CountAsync(host)).Should().Be(0);
        (await person.GetAsync($"{route}/publication")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"expectedScheduledAt\":null")]
    [InlineData(",\"expectedScheduledAt\":\"soon\"")]
    public async Task Queue_ShouldAnswer400_WhenTheTimeIsMissing(string time)
    {
        await using var host = await PostHost.CreateAsync();
        using var person = await host.SignedInAsync(Owner);
        var plan = await PostHost.PlanAsync(person, await PostHost.SaveAsync(person, "Caption"));
        using var content = new StringContent(
            $$"""
            {"expectedDraftRevision":1,"connectionId":"telegram","expectedConnectionRevision":1,
             "operationId":"{{Guid.NewGuid()}}"{{time}}}
            """,
            System.Text.Encoding.UTF8,
            "application/json");

        var problem = await PostHost.ReadAsync(
            await person.PostAsync($"{Schedules}/{plan.GetProperty("id").GetString()}/queue", content),
            HttpStatusCode.BadRequest);

        problem.GetRawText().Should().ContainEquivalentOf("expectedScheduledAt");
        (await CountAsync(host)).Should().Be(0);
    }

    [Fact]
    public async Task Queue_ShouldTakeTheSameInstant_InWhateverZoneItIsSent()
    {
        await using var host = await PostHost.CreateAsync();
        using var person = await host.SignedInAsync(Owner);
        var plan = await PostHost.PlanAsync(person, await PostHost.SaveAsync(person, "Caption"));
        var stands = plan.GetProperty("scheduledAt").GetDateTimeOffset();
        var seen = DateTimeOffset.FromUnixTimeMilliseconds(stands.ToUnixTimeMilliseconds())
            .ToOffset(TimeSpan.FromHours(5));

        var refused = await QueueAsync(
            person, $"{Schedules}/{plan.GetProperty("id").GetString()}", seen, HttpStatusCode.Conflict);

        refused.GetProperty("reason").GetString().Should().Be("not_configured", "only the test's channel is off");
    }

    private static async Task<JsonElement> QueueAsync(
        HttpClient client, string route, DateTimeOffset expectedScheduledAt, HttpStatusCode status)
    {
        var input = new
        {
            expectedDraftRevision = 1,
            connectionId = "telegram",
            expectedConnectionRevision = 1,
            operationId = Guid.NewGuid(),
            expectedScheduledAt,
        };
        return await PostHost.ReadAsync(await client.PostAsJsonAsync($"{route}/queue", input), status);
    }

    private static async Task<long> CountAsync(PostHost host)
    {
        await using var connection = new NpgsqlConnection(host.Host.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM marketing.publication_operations", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
