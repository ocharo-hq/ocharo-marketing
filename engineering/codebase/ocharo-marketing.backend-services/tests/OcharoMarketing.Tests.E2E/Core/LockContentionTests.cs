using System.Net;
using AwesomeAssertions;
using Npgsql;
using OcharoMarketing.Tests.E2E.Posts;
using OcharoMarketing.Tests.Support;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Core;

/// <summary>Covers a write that lost its lock to another update: it answers 409.</summary>
public sealed class LockContentionTests
{
    [Fact]
    public async Task Write_ShouldReturn409WorkspaceBusy_WhenAnotherUpdateHoldsTheRow()
    {
        var database = new NpgsqlConnectionStringBuilder(await MarketingPostgres.CreateDatabaseAsync())
        {
            Options = "-c lock_timeout=200",
        };
        await using var host = await MarketingHost.CreateAsync(
            new Dictionary<string, string?>(), connectionString: database.ConnectionString);
        using var owner = await SignedIn(host.Factory, Owner);
        await using var holder = new NpgsqlConnection(host.ConnectionString);
        await holder.OpenAsync();
        await using (var insert = new NpgsqlCommand(
            """INSERT INTO marketing.drafts (id, revision, json) VALUES ('held', 1, '{"id":"held"}')""", holder))
            await insert.ExecuteNonQueryAsync();
        await using var hold = await holder.BeginTransactionAsync();
        await using var lockRow = new NpgsqlCommand(
            "SELECT 1 FROM marketing.drafts WHERE id = 'held' FOR UPDATE", holder, hold);
        await lockRow.ExecuteNonQueryAsync();

        var refused = await PostHost.ReadAsync(
            await owner.PostAsync("/api/marketing/drafts/held/archive", null), HttpStatusCode.Conflict);

        refused.GetProperty("title").GetString().Should().Be("Workspace busy");
    }
}
