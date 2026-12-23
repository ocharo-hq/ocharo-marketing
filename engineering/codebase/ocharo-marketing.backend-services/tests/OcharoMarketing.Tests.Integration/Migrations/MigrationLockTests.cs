using System.Collections.Concurrent;
using System.Diagnostics;
using AwesomeAssertions;
using Npgsql;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Migrations;

/// <summary>Covers migration 003 beside the serving release: no deadlock and no lost enquiry.</summary>
public sealed class MigrationLockTests : IAsyncLifetime
{
    private const string Apply = "003-closed-vocabularies-and-inquiries/Apply.sql";

    /// <summary>What the earlier release locks while it saves: its tables' rows, in its order.</summary>
    private static readonly Dictionary<string, string> Saves = new()
    {
        ["draft"] = """
            SELECT 1 FROM marketing.assets WHERE id = 'asset' FOR SHARE;
            UPDATE marketing.drafts SET revision = 2 WHERE id = 'draft';
            INSERT INTO marketing.draft_revisions VALUES ('draft:2', 'draft', 2, '{}');
            """,
        ["plan"] = """
            SELECT 1 FROM marketing.schedules WHERE id = 'plan' FOR UPDATE;
            UPDATE marketing.publication_operations SET attempts = 1 WHERE schedule_id = 'plan';
            UPDATE marketing.schedules SET status = 'queued', json = json || '{"status":"queued"}' WHERE id = 'plan';
            """,
        ["follow-up"] = """
            UPDATE marketing.metadata SET json = json || '{"status":"contacted","revision":2}'
                WHERE id = 'inquiry:a1';
            INSERT INTO marketing.metadata VALUES ('inquiry-activity:a1:0000000002', '{"revision":2,
                "recordedAt":"2026-12-02T08:00:00Z","actor":"member","status":"contacted"}');
            """,
        ["job"] = """
            UPDATE marketing.generation_jobs SET status = 'completed', json = json || '{"status":"completed"}'
                WHERE id = 'card';
            INSERT INTO marketing.assets VALUES ('card-image', '{"createdAt":"2026-12-02T08:00:00Z"}', '', 'file');
            UPDATE marketing.products SET json = json || '{"name":"Vest"}' WHERE id = 'nimcha';
            """,
    };

    /// <summary>The reads the earlier release's desk joins, and those of one table.</summary>
    private static readonly string[] Reads =
    [
        "SELECT count(*) FROM marketing.schedules AS p JOIN marketing.draft_revisions AS r ON r.draft_id = p.draft_id",
        "SELECT count(*) FROM marketing.publication_operations AS o "
            + "JOIN marketing.schedules AS p ON p.id = o.schedule_id",
        "SELECT (SELECT count(*) FROM marketing.drafts) + (SELECT count(*) FROM marketing.assets) "
            + "+ (SELECT count(*) FROM marketing.products) + (SELECT count(*) FROM marketing.generation_jobs) "
            + "+ (SELECT count(*) FROM marketing.metadata)",
    ];

    private readonly MarketingDatabase database = new();

    public async Task InitializeAsync()
    {
        await database.InitializeAsync();
        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);
        await RunAsync("""
            INSERT INTO marketing.products VALUES ('nimcha', '{"id":"nimcha"}');
            INSERT INTO marketing.assets VALUES ('asset', '{"createdAt":"2026-12-01T08:00:00Z"}', '', 'file');
            INSERT INTO marketing.drafts VALUES ('draft', 1, 1, '{"updatedAt":"2026-12-01T08:00:00Z"}');
            INSERT INTO marketing.draft_revisions VALUES ('draft:1', 'draft', 1, '{}');
            INSERT INTO marketing.schedules VALUES ('plan', 'draft', 1, '2026-12-24T10:00:00Z', 'planned',
                '{"channel":"telegram","status":"planned"}');
            INSERT INTO marketing.publication_operations (id, schedule_id, provider, connection_id,
                connection_revision, configuration_stamp, status, due_at, attempts, json)
                VALUES ('op', 'plan', 'telegram', 'telegram', 1, 'stamp', 'queued', '2026-12-24T10:00:00Z', 0,
                    '{"status":"queued"}');
            INSERT INTO marketing.generation_jobs (id, kind, status, payload_json, json, created_at, attempts)
                VALUES ('card', 'card', 'running', '{"html":"<p>"}', '{"kind":"card","status":"running"}',
                    '2026-12-01T08:00:00Z', 1);
            """);
        await RunAsync(Inquiry("a1"));
    }

    public Task DisposeAsync() => database.DisposeAsync();

    [Theory]
    [InlineData("draft", 300)]
    [InlineData("draft", 2500)]
    [InlineData("plan", 300)]
    [InlineData("plan", 2500)]
    [InlineData("follow-up", 300)]
    [InlineData("follow-up", 2500)]
    [InlineData("job", 300)]
    [InlineData("job", 5000)]
    public async Task Apply_ShouldFinishBesideAnOpenSaveAndConstantUse(string save, int heldFor)
    {
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        await using var writer = await source.OpenConnectionAsync();
        await using var transaction = await writer.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand(Saves[save], writer, transaction))
            await command.ExecuteNonQueryAsync();
        var failures = new ConcurrentQueue<string>();
        var sent = new ConcurrentQueue<string>();
        var served = 0;
        var slowest = 0L;
        using var done = new CancellationTokenSource();
        var users = Reads.Select(sql => LoopAsync(async () =>
        {
            var watch = Stopwatch.StartNew();
            await using var read = source.CreateCommand(sql);
            await read.ExecuteScalarAsync();
            Interlocked.Increment(ref served);
            InterlockedMax(ref slowest, watch.ElapsedMilliseconds);
        })).Append(LoopAsync(async () =>
        {
            // The public form of the earlier release goes on saving where it always did.
            var id = Guid.NewGuid().ToString("N");
            await using var insert = source.CreateCommand(Inquiry(id));
            await insert.ExecuteNonQueryAsync();
            sent.Enqueue(id);
        })).ToArray();

        var migrate = Task.Run(() => MarketingMigrations.ApplyAsync(database.ConnectionString));
        await Task.Delay(heldFor);
        await transaction.CommitAsync();
        var (exit, output, error) = await migrate;
        await done.CancelAsync();
        await Task.WhenAll(users);

        exit.Should().Be(0, output + error);
        failures.Should().BeEmpty();
        served.Should().BePositive();
        slowest.Should().BeLessThan(4000, "a read waits behind one short lock at most");
        await FinishedAsync();
        await RunAsync("SELECT marketing.adopt_earlier_rows()");
        (await TextAsync("SELECT string_agg(id, ' ' ORDER BY id) FROM marketing.inquiries"))
            .Should().Be(string.Join(' ', sent.Append("a1").Order(StringComparer.Ordinal)));
        (await TextAsync("SELECT count(*)::text FROM marketing.metadata")).Should().Be("0");
        if (save == "follow-up")
            (await TextAsync("SELECT i.status || i.revision || a.actor FROM marketing.inquiries AS i "
                + "JOIN marketing.inquiry_activities AS a ON a.inquiry_id = i.id")).Should().Be("contacted2member");

        async Task LoopAsync(Func<Task> use)
        {
            while (!done.IsCancellationRequested)
            {
                try { await use(); }
                catch (PostgresException exception)
                {
                    failures.Enqueue($"{exception.SqlState} {exception.MessageText}");
                }
                await Task.Delay(15);
            }
        }
    }

    [Fact]
    public async Task Apply_ShouldFinishAStoppedRun_WhereverItStopped()
    {
        var statements = await MarketingMigrations.ReadStatementsAsync(Apply);
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();

        // Each round stops one statement later than the one before and starts over, as a repeated deploy does.
        for (var stopped = 1; stopped <= statements.Count; stopped++)
        {
            foreach (var statement in statements.Take(stopped))
            {
                await using var command = new NpgsqlCommand(statement, connection);
                await command.ExecuteNonQueryAsync();
            }
        }
        await RunAsync("UPDATE pg_index SET indisvalid = false "
            + "WHERE indexrelid = 'marketing.ix_drafts_updated_at_id'::regclass");

        var (exit, output, error) = await MarketingMigrations.ApplyAsync(database.ConnectionString);

        exit.Should().Be(0, output + error);
        await FinishedAsync();
    }

    /// <summary>Expects every index valid, every check validated and the finished shape in place.</summary>
    private async Task FinishedAsync()
    {
        (await TextAsync("SELECT string_agg(indexrelid::regclass::text, ' ') FROM pg_index WHERE NOT indisvalid"))
            .Should().BeNull();
        (await TextAsync("SELECT string_agg(conname, ' ') FROM pg_constraint WHERE NOT convalidated"))
            .Should().BeNull();
        (await TextAsync("SELECT string_agg(indexname, ' ' ORDER BY indexname) FROM pg_indexes "
            + "WHERE schemaname = 'marketing' "
            + "AND (tablename IN ('drafts', 'assets') OR indexname LIKE 'ux_schedules%')"))
            .Should().Be("ix_assets_archived_created_at_id ix_assets_created_at_id ix_drafts_archived_updated_at_id "
                + "ix_drafts_updated_at_id pk_assets pk_drafts ux_schedules_live_slot");
        (await TextAsync("SELECT string_agg(table_name || '.' || column_name, ' ' ORDER BY table_name, column_name) "
            + "FROM information_schema.columns WHERE table_schema = 'marketing' AND is_nullable = 'NO' "
            + "AND column_name IN ('channel', 'source', 'updated_at', 'created_at') "
            + "AND table_name IN ('schedules', 'products', 'drafts', 'assets')"))
            .Should().Be("assets.created_at drafts.updated_at products.source schedules.channel");
    }

    private static string Inquiry(string id) => $$"""
        INSERT INTO marketing.metadata VALUES ('inquiry:{{id}}', '{"id":"{{id}}","fingerprint":"{{id}}",
            "name":"Reader","contactMethod":"email","contact":"reader@example.test","message":"Hello",
            "sourcePath":"/journal/","consent":true,"createdAt":"2026-12-01T08:00:00Z","status":"new","revision":1}')
        """;

    private Task RunAsync(string sql) => TextAsync(sql);

    private async Task<string?> TextAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString() is { Length: > 0 } text ? text : null;
    }

    private static void InterlockedMax(ref long target, long value)
    {
        long seen;
        while (value > (seen = Interlocked.Read(ref target))
            && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }
}
