using AwesomeAssertions;
using Npgsql;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Migrations;

/// <summary>Covers a plan cancelled while its delivery waited: 003 and the host settle that delivery.</summary>
public sealed class CancelledPlanTests : IAsyncLifetime
{
    private const string Deliveries = "SELECT string_agg(id || '=' || status || '/' || (json ->> 'status') || '/' "
        + "|| (json ->> 'phase') || CASE WHEN claim_token IS NULL AND lease_expires_at IS NULL THEN '' "
        + "ELSE ' claimed' END, ', ' ORDER BY id) FROM marketing.publication_operations";

    private readonly MarketingDatabase database = new();

    public Task InitializeAsync() => database.InitializeAsync();
    public Task DisposeAsync() => database.DisposeAsync();

    [Theory]
    [InlineData("queued", false, "cancelled/cancelled/cancelled")]
    [InlineData("held", false, "cancelled/cancelled/cancelled")]
    [InlineData("running", false, "cancelled/cancelled/cancelled")]
    [InlineData("running", true, "unknown/unknown/reconciliation_required")]
    [InlineData("held", true, "unknown/unknown/reconciliation_required")]
    [InlineData("published", true, "published/published/authorized claimed")]
    [InlineData("failed", true, "failed/failed/authorized claimed")]
    public async Task Apply_ShouldSettleTheDeliveryOfACancelledPlan(string status, bool isDispatched, string settled)
    {
        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);
        await PlanAsync("gone", "cancelled");
        await OperationAsync("gone", status, isDispatched);
        await PlanAsync("live", "queued");
        await OperationAsync("live", "queued");

        await ApplyAsync();

        (await TextAsync(Deliveries)).Should().Be($"op-gone={settled}, op-live=queued/queued/authorized claimed");
        (await TextAsync("SELECT string_agg(id || '=' || status, ' ' ORDER BY id) FROM marketing.schedules"))
            .Should().Be("gone=cancelled live=queued");
    }

    [Fact]
    public async Task Apply_ShouldTellTheOperatorWhy()
    {
        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);
        await PlanAsync("unsent", "cancelled");
        await OperationAsync("unsent", "queued");
        await PlanAsync("uncertain", "cancelled");
        await OperationAsync("uncertain", "running", isDispatched: true);

        await ApplyAsync();

        (await TextAsync("SELECT json ->> 'message' FROM marketing.publication_operations WHERE id = 'op-unsent'"))
            .Should().Be("Cancelled by a member.", "the delivery carries its plan's own reason");
        (await TextAsync("SELECT json ->> 'message' FROM marketing.publication_operations WHERE id = 'op-uncertain'"))
            .Should().Contain("Check the channel").And.Contain("never sent again");
    }

    [Fact]
    public async Task Host_ShouldSettleWhatTheEarlierImageCancelledAfterTheMigration_Once()
    {
        await PlanAsync("late", "cancelled");
        await OperationAsync("late", "queued");
        await PlanAsync("replanned", "planned");
        await using var db = database.NewContext();
        var repository = new MarketingRepository(db);

        await repository.AdoptEarlierRowsAsync(default);
        var settled = await TextAsync(Deliveries);
        await repository.AdoptEarlierRowsAsync(default);

        settled.Should().Be("op-late=cancelled/cancelled/cancelled");
        (await TextAsync(Deliveries)).Should().Be(settled);
        (await TextAsync("SELECT string_agg(id || '=' || status, ' ' ORDER BY id) FROM marketing.schedules"))
            .Should().Be("late=cancelled replanned=planned");
    }

    [Fact]
    public async Task Rollback_ShouldKeepTheSettledDeliveryAndDropTheFunction()
    {
        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);
        await PlanAsync("gone", "cancelled");
        await OperationAsync("gone", "queued");
        await ApplyAsync();

        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);

        (await TextAsync("SELECT status FROM marketing.publication_operations")).Should().Be("cancelled");
        (await TextAsync("SELECT string_agg(proname, ' ') FROM pg_proc "
            + "WHERE pronamespace = 'marketing'::regnamespace")).Should().BeNull();
    }

    private async Task ApplyAsync()
    {
        var (exit, output, error) = await MarketingMigrations.ApplyAsync(database.ConnectionString);
        exit.Should().Be(0, output + error);
    }

    /// <summary>Writes a plan of one draft revision, channel and time, at the schema's current level.</summary>
    private async Task PlanAsync(string id, string status)
    {
        var hasChannel = await TextAsync("SELECT 1 FROM information_schema.columns WHERE table_schema = 'marketing' "
            + "AND table_name = 'schedules' AND column_name = 'channel'") is not null;
        await TextAsync($$"""
            INSERT INTO marketing.schedules (id, draft_id, draft_revision, scheduled_at, status, json
                {{(hasChannel ? ", channel" : "")}})
            VALUES ('{{id}}', 'draft', 1, '2026-12-24T10:00:00Z', '{{status}}',
                '{"id":"{{id}}","channel":"telegram","status":"{{status}}","message":"Cancelled by a member."}'
                {{(hasChannel ? ", 'telegram'" : "")}})
            """);
    }

    /// <summary>Writes a plan's delivery as a worker holds it, its dispatch begun or not.</summary>
    private Task OperationAsync(string schedule, string status, bool isDispatched = false) => TextAsync($$"""
        INSERT INTO marketing.publication_operations (id, schedule_id, provider, connection_id, connection_revision,
            configuration_stamp, status, due_at, attempts, claim_token, lease_expires_at, dispatch_started_at, json)
        VALUES ('op-{{schedule}}', '{{schedule}}', 'telegram', 'telegram', 1, 'stamp', '{{status}}',
            '2026-12-24T10:00:00Z', 1, 'token', '2026-12-24T10:10:00Z',
            {{(isDispatched ? "'2026-12-24T10:00:01Z'" : "NULL")}},
            '{"id":"op-{{schedule}}","status":"{{status}}","phase":"authorized"}')
        """);

    private async Task<string?> TextAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString() is { Length: > 0 } text ? text : null;
    }
}
