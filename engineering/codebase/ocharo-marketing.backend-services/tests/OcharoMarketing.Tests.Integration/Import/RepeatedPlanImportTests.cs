using System.Text.Json;
using AwesomeAssertions;
using Npgsql;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Import;

/// <summary>Covers a store with repeated or cancelled plans: the import repairs them as migration 003 does.</summary>
public sealed class RepeatedPlanImportTests : IAsyncLifetime
{
    private const string Plans = "SELECT string_agg(plan.id || '=' || plan.status || '/' || (plan.json ->> 'status') "
        + "|| COALESCE(' op ' || operation.status || '/' || (operation.json ->> 'status'), ''), ', ' ORDER BY plan.id) "
        + "FROM marketing.schedules AS plan "
        + "LEFT JOIN marketing.publication_operations AS operation ON operation.schedule_id = plan.id "
        + "WHERE plan.id <> 'plan-1'";

    private readonly MarketingDatabase database = new();
    private readonly string root =
        Path.Combine(Path.GetTempPath(), "ocharo-marketing-import", Guid.NewGuid().ToString("N"));

    private string Store => Path.Combine(root, "marketing.db");

    public Task InitializeAsync() => database.InitializeAsync();

    public async Task DisposeAsync()
    {
        await database.DisposeAsync();
        try { Directory.Delete(root, true); } catch (IOException) { }
    }

    [Fact]
    public async Task Import_ShouldKeepThePlanFurthestInDeliveryAndCancelItsRepeats()
    {
        LegacyStore.Create(Store);
        Plan("a-first", "planned");
        Plan("b-queued", "queued", operation: "queued");
        Plan("c-queued-later", "queued", operation: "queued");
        Plan("d-other-time", "planned", at: 1790624209999);

        (await ImportAsync("--dry-run")).Outcome.Should().Be("verified");
        (await ImportAsync()).Outcome.Should().Be("imported");

        (await TextAsync(Plans)).Should().Be("a-first=cancelled/cancelled, b-queued=queued/queued op queued/queued, "
            + "c-queued-later=cancelled/cancelled op cancelled/cancelled, d-other-time=planned/planned");
        (await TextAsync("SELECT json ->> 'message' FROM marketing.schedules WHERE id = 'a-first'"))
            .Should().Be("Cancelled by an upgrade: another plan already holds this draft, channel and time.");
    }

    [Fact]
    public async Task Import_ShouldKeepTheOldestPlan_WhenEqualPlansRepeat()
    {
        LegacyStore.Create(Store);
        Plan("z-oldest", "planned");
        Plan("a-later", "planned");

        (await ImportAsync()).Outcome.Should().Be("imported");

        (await TextAsync(Plans)).Should().Be("a-later=cancelled/cancelled, z-oldest=planned/planned");
    }

    [Fact]
    public async Task Import_ShouldSettleADelivery_WhenItsPlanWasCancelled()
    {
        LegacyStore.Create(Store);
        Plan("a-unsent", "cancelled", operation: "queued");
        Plan("b-uncertain", "cancelled", operation: "running", dispatchedAt: "1790924400000");

        (await ImportAsync()).Outcome.Should().Be("imported");

        (await TextAsync(Plans)).Should().Be("a-unsent=cancelled/cancelled op cancelled/cancelled, "
            + "b-uncertain=cancelled/cancelled op unknown/unknown");
    }

    [Fact]
    public async Task Import_ShouldOnlyRetireTheStore_WhenItsRepairedPlansWereAlreadyCopied()
    {
        LegacyStore.Create(Store);
        Plan("a-first", "planned");
        Plan("b-repeat", "planned");
        var retired = (await ImportAsync()).Result.GetProperty("retired")[0].GetString()!;
        // A run that committed but stopped before renaming leaves the store beside the copy.
        File.Copy(Path.Combine(root, retired), Store);

        (await ImportAsync("--dry-run")).Outcome.Should().Be("already-imported");
        (await ImportAsync()).Outcome.Should().Be("already-imported");

        File.Exists(Store).Should().BeFalse();
        (await TextAsync(Plans)).Should().Be("a-first=planned/planned, b-repeat=cancelled/cancelled");
    }

    [Fact]
    public async Task Import_ShouldSayHowManyPlansItSettled_AndNameNone()
    {
        LegacyStore.Create(Store);
        Plan("a-first", "queued", operation: "queued");
        Plan("b-repeat", "queued", operation: "queued");

        var run = await ImportAsync();

        run.Output.Should().Contain("Repaired as migration 003 does: 1 plan(s), 1 delivery(ies).");
        run.Output.Should().NotContain("a-first").And.NotContain("b-repeat");
    }

    /// <summary>Adds a plan of one draft revision, channel and time to the store, with its delivery if named.</summary>
    private void Plan(
        string id,
        string status,
        string? operation = null,
        string dispatchedAt = "NULL",
        long at = 1790624300000)
    {
        LegacyStore.Execute(Store, $$"""
            INSERT INTO "Schedules" VALUES ('{{id}}', 'draft-1', 2, {{at}}, '{{status}}',
                '{"id":"{{id}}","channel":"telegram","status":"{{status}}","message":"Saved."}')
            """);
        if (operation is null) return;
        LegacyStore.Execute(Store, $$"""
            INSERT INTO "PublicationOperations" VALUES ('op-{{id}}', '{{id}}', 'telegram', 'telegram', 3, 'stamp-1',
                '{{operation}}', {{at}}, NULL, NULL, {{dispatchedAt}}, 0,
                '{"id":"op-{{id}}","status":"{{operation}}"}')
            """);
    }

    /// <summary>Runs the verb with the store in the data folder and returns its outcome and output.</summary>
    private async Task<(string? Outcome, string Output, JsonElement Result)> ImportAsync(params string[] arguments)
    {
        var settings = MarketingTestIdentity.Settings();
        settings["DatabaseSettings:ConnectionString"] = database.ConnectionString;
        settings["Marketing:DataDirectory"] = root;
        var (exit, output, _) = await MarketingPostgres.RunVerbAsync(settings, ["import-sqlite", .. arguments]);
        exit.Should().Be(0, output);
        var line = output.TrimEnd().Split('\n')[^1];
        var result = JsonDocument.Parse(line["import-result ".Length..]).RootElement.Clone();
        return (result.GetProperty("outcome").GetString(), output, result);
    }

    private async Task<string?> TextAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString() is { Length: > 0 } text ? text : null;
    }
}
