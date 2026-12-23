using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Infrastructure.Core.BackgroundServices;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Migrations;

/// <summary>Covers the columns 003 fills, and the rows an earlier image writes before the restart.</summary>
public sealed class EarlierRowsTests : IAsyncLifetime
{
    private const string State = "SELECT md5(string_agg(part, '|')) FROM ("
        + "SELECT (SELECT string_agg(x::text, ',' ORDER BY x::text) FROM marketing.metadata AS x) AS part "
        + "UNION ALL SELECT (SELECT string_agg(x::text, ',' ORDER BY x::text) FROM marketing.inquiries AS x) "
        + "UNION ALL SELECT (SELECT string_agg(x::text, ',' ORDER BY x::text) FROM marketing.inquiry_activities AS x) "
        + "UNION ALL SELECT (SELECT string_agg(x::text, ',' ORDER BY x::text) FROM marketing.drafts AS x) "
        + "UNION ALL SELECT (SELECT string_agg(x::text, ',' ORDER BY x::text) FROM marketing.assets AS x)) AS parts";

    private readonly MarketingDatabase database = new();

    public Task InitializeAsync() => database.InitializeAsync();
    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Apply_ShouldFillTheInstantsAndDropAFinishedCardsDocument()
    {
        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);
        await TextAsync("""
            INSERT INTO marketing.drafts VALUES
                ('open', 1, NULL, '{"updatedAt":"2026-12-01T13:00:00+05:00"}'),
                ('archived', 1, NULL, '{"updatedAt":"2026-12-01T08:00:00Z","archivedAt":"2026-12-02T08:00:00Z"}');
            INSERT INTO marketing.assets VALUES
                ('dated', '{"createdAt":"2026-12-01T08:00:00Z","archivedAt":"2026-12-03T08:00:00Z"}', '', 'file'),
                ('undated', '{}', '', 'file');
            INSERT INTO marketing.generation_jobs (id, kind, status, payload_json, json, created_at, attempts)
            SELECT kind || '-' || status, kind, status, '{"html":"<p>","presetId":"t02-bone"}',
                jsonb_build_object('kind', kind, 'status', status), now(), 1
            FROM unnest(ARRAY['card', 'image']) AS kind,
                unnest(ARRAY['queued', 'running', 'completed', 'failed', 'unknown']) AS status;
            """);

        var (exit, output, error) = await MarketingMigrations.ApplyAsync(database.ConnectionString);

        exit.Should().Be(0, output + error);
        (await TextAsync("SELECT string_agg(id || ' ' || to_char(updated_at AT TIME ZONE 'UTC', 'MM-DD HH24') || ' ' "
            + "|| COALESCE(to_char(archived_at AT TIME ZONE 'UTC', 'MM-DD HH24'), '-'), ', ' ORDER BY id) "
            + "FROM marketing.drafts")).Should().Be("archived 12-01 08 12-02 08, open 12-01 08 -");
        (await TextAsync("SELECT string_agg(id || ' ' || to_char(created_at AT TIME ZONE 'UTC', 'YYYY-MM-DD') || ' ' "
            + "|| COALESCE(to_char(archived_at AT TIME ZONE 'UTC', 'MM-DD'), '-'), ', ' ORDER BY id) "
            + "FROM marketing.assets")).Should().Be("dated 2026-12-01 12-03, undated 1970-01-01 -");
        (await TextAsync("SELECT string_agg(id, ' ' ORDER BY id) FROM marketing.generation_jobs "
            + "WHERE payload_json ? 'html'")).Should().Be("card-queued card-running image-completed image-failed "
                + "image-queued image-running image-unknown");
        (await TextAsync("SELECT count(*)::text FROM marketing.generation_jobs "
            + "WHERE payload_json ->> 'presetId' = 't02-bone'")).Should().Be("10");
    }

    [Fact]
    public async Task Rollback_ShouldDropTheInstantsAndTheFunction()
    {
        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);

        (await TextAsync("SELECT string_agg(table_name || '.' || column_name, ' ') FROM information_schema.columns "
            + "WHERE table_schema = 'marketing' AND table_name IN ('drafts', 'assets') "
            + "AND column_name IN ('updated_at', 'created_at', 'archived_at')")).Should().BeNull();
        (await TextAsync("SELECT string_agg(indexname, ' ') FROM pg_indexes WHERE schemaname = 'marketing' "
            + "AND tablename IN ('drafts', 'assets') AND indexname LIKE 'ix_%'")).Should().BeNull();
        (await TextAsync("SELECT to_regproc('marketing.adopt_earlier_rows')::text")).Should().BeNull();
    }

    [Fact]
    public async Task Adopt_ShouldTakeOverWhatTheEarlierImageWrote_Once()
    {
        await TextAsync("""
            INSERT INTO marketing.drafts (id, revision, json)
                VALUES ('draft', 1, '{"updatedAt":"2026-12-01T08:00:00Z"}');
            INSERT INTO marketing.assets (id, json, blob_path)
                VALUES ('asset', '{"createdAt":"2026-12-01T08:00:00Z"}', '');
            INSERT INTO marketing.metadata VALUES
                ('inquiry-activity:late:0000000002', '{"revision":2,"recordedAt":"2026-12-02T08:00:00Z",
                    "actor":"member","status":"contacted","note":"Called"}'),
                ('setting:automation', '{"slots":[],"autoSyncHours":6}'),
                ('setting:blog-announced', '{"https://blog.test/a/":"draft"}'),
                ('setting:automation-run', '{"lastFillPlanned":1}');
            """);
        await TextAsync(Inquiry("late", "words", "\"status\":\"contacted\",\"revision\":2,\"note\":\"Called\""));

        (await AdoptAsync()).Should().Be(1);
        var taken = await TextAsync(State);
        (await AdoptAsync()).Should().Be(0);

        (await TextAsync(State)).Should().Be(taken, "a second pass finds nothing");
        (await TextAsync("SELECT i.name || ' ' || i.status || ' ' || i.revision || ' ' || a.note "
            + "FROM marketing.inquiries AS i JOIN marketing.inquiry_activities AS a ON a.inquiry_id = i.id"))
            .Should().Be("Reader contacted 2 Called");
        (await TextAsync("SELECT string_agg(id, ' ') FROM marketing.metadata")).Should().Be("setting:automation-run");
        (await TextAsync("SELECT (SELECT json ->> 'autoSyncHours' FROM marketing.automation_settings) "
            + "|| (SELECT draft_id FROM marketing.announced_stories)")).Should().Be("6draft");
        (await TextAsync("SELECT (SELECT updated_at FROM marketing.drafts) = '2026-12-01T08:00:00Z' "
            + "AND (SELECT created_at FROM marketing.assets) = '2026-12-01T08:00:00Z'")).Should().Be("True");
    }

    [Fact]
    public async Task Adopt_ShouldKeepOneEnquiry_WhenBothImagesGotTheSameOne()
    {
        await TextAsync(Inquiry("same", "words"));
        await AdoptAsync();
        await TextAsync("UPDATE marketing.inquiries SET status = 'closed', note = 'Sold'");
        await TextAsync(Inquiry("same", "words"));

        (await AdoptAsync()).Should().Be(0);

        (await TextAsync("SELECT string_agg(id || status || note, ' ') FROM marketing.inquiries"))
            .Should().Be("sameclosedSold", "the repeat changes nothing");
        (await TextAsync("SELECT count(*)::text FROM marketing.metadata")).Should().Be("0");
    }

    [Fact]
    public async Task Adopt_ShouldKeepBothEnquiries_WhenOneReferenceCarriesOtherWords()
    {
        await TextAsync(Inquiry("same", "first-words"));
        await AdoptAsync();
        await TextAsync(Inquiry("same", "other-words"));

        (await AdoptAsync()).Should().Be(1);

        (await TextAsync("SELECT string_agg(id || '=' || fingerprint, ' ' ORDER BY id) FROM marketing.inquiries"))
            .Should().Be("same=first-words same-other-wo=other-words");
    }

    [Fact]
    public async Task Adopt_ShouldKeepTheSettingsAndStoriesAlreadyTakenOver()
    {
        await TextAsync("""
            INSERT INTO marketing.automation_settings VALUES (1, 4, '{"autoSyncHours":12}');
            INSERT INTO marketing.announced_stories VALUES ('https://blog.test/a/', 'kept');
            INSERT INTO marketing.metadata VALUES ('setting:automation', '{"autoSyncHours":6}'),
                ('setting:blog-announced', '{"https://blog.test/a/":"other","https://blog.test/b/":"new"}');
            """);

        await AdoptAsync();

        (await TextAsync("SELECT revision || (json ->> 'autoSyncHours') FROM marketing.automation_settings"))
            .Should().Be("412");
        (await TextAsync("SELECT string_agg(draft_id, ' ' ORDER BY link) FROM marketing.announced_stories"))
            .Should().Be("kept new");
    }

    [Fact]
    public async Task Host_ShouldTakeOverEnquiries_AtItsStartAndUntilTheEarlierImageIsGone()
    {
        var time = new FakeTimeProvider();
        await using var provider = new ServiceCollection()
            .AddScoped<IMarketingRepository>(_ => new MarketingRepository(database.NewContext()))
            .BuildServiceProvider();
        using var service = new EarlierRowsBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<EarlierRowsBackgroundService>.Instance,
            time,
            MarketingPostgres.NoStore());
        await TextAsync(Inquiry("before", "words"));

        await service.StartAsync(default);
        await UntilAsync("before", advance: null);
        await TextAsync(Inquiry("after", "words"));
        await UntilAsync("after before", time);

        // Past the window the service ends by itself.
        for (var pass = 0; pass < 200 && service.ExecuteTask is { IsCompleted: false }; pass++)
        {
            time.Advance(EarlierRowsBackgroundService.PassEvery);
            await Task.Delay(50);
        }
        service.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
        await service.StopAsync(default);
    }

    /// <summary>Waits until the desk holds exactly these enquiries, moving the clock a pass at a time.</summary>
    private async Task UntilAsync(string ids, FakeTimeProvider? advance)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await TextAsync("SELECT string_agg(id, ' ' ORDER BY id) FROM marketing.inquiries") == ids) return;
            if (attempt % 10 == 9) advance?.Advance(EarlierRowsBackgroundService.PassEvery);
            await Task.Delay(50);
        }
        Assert.Fail($"The enquiries {ids} were not taken over.");
    }

    private async Task<int> AdoptAsync()
    {
        await using var db = database.NewContext();
        return await new MarketingRepository(db).AdoptEarlierRowsAsync(default);
    }

    /// <summary>The earlier image's insert of an enquiry, new unless its follow-up says otherwise.</summary>
    private static string Inquiry(
        string id, string fingerprint, string followUp = "\"status\":\"new\",\"revision\":1") => $$"""
        INSERT INTO marketing.metadata VALUES ('inquiry:{{id}}', '{"id":"{{id}}","fingerprint":"{{fingerprint}}",
            "name":"Reader","contactMethod":"email","contact":"reader@example.test","message":"Hello",
            "sourcePath":"/journal/","consent":true,"createdAt":"2026-12-01T08:00:00Z",{{followUp}}}')
        """;

    private async Task<string?> TextAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString() is { Length: > 0 } text ? text : null;
    }
}
