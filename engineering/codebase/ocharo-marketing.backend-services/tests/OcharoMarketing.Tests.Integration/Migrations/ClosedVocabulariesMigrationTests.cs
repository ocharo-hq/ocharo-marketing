using AwesomeAssertions;
using Npgsql;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Migrations;

/// <summary>Covers migration 003 over an earlier image's rows: moved, repaired or refused, and rolled back.</summary>
public sealed class ClosedVocabulariesMigrationTests : IAsyncLifetime
{
    private const string Folder = "003-closed-vocabularies-and-inquiries";
    private const string Reason =
        "Cancelled by an upgrade: another plan already holds this draft, channel and time.";
    private const string Metadata = "SELECT string_agg(id || ' ' || jsonb_strip_nulls(json)::text, E'\\n' ORDER BY id) "
        + "FROM marketing.metadata";
    private const string Checks = "SELECT string_agg(conname, ' ' ORDER BY conname) FROM pg_constraint "
        + "WHERE contype = 'c' AND connamespace = 'marketing'::regnamespace";

    private readonly MarketingDatabase database = new();

    public async Task InitializeAsync()
    {
        await database.InitializeAsync();
        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);
    }

    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Apply_ShouldMoveEveryRowIntoItsColumnOrTable_WhenTheDatabaseHoldsRows()
    {
        await FillAsync();

        await ApplyAsync();

        (await RowAsync("SELECT channel, status FROM marketing.schedules WHERE id = 'plan-1'"))
            .Should().Equal("telegram", "planned");
        (await RowAsync("SELECT string_agg(id || '=' || source, ' ' ORDER BY id), count(withdrawn_at) "
            + "FROM marketing.products")).Should().Equal("abaya=catalogue nimcha=seed vest=platform", 0L);
        (await RowAsync("SELECT id, name, contact_method, contact, message, source_path, product_id, "
            + "is_product_unverified, has_consent, status, revision, note, assigned_to, next_step "
            + "FROM marketing.inquiries WHERE id = 'a1'")).Should().Equal("a1", "Жилет", "telegram", "@reader",
                "Which size?", "/catalogue/", "nimcha", false, true, "contacted", 2, "Called", "Atelier", "Reply");
        (await RowAsync("SELECT created_at = '2026-09-29T07:34:56.123456Z', updated_at = '2026-09-29T08:00:00Z', "
            + "follow_up_at = '2026-10-01T12:00:00Z' FROM marketing.inquiries WHERE id = 'a1'"))
            .Should().Equal(true, true, true);
        (await RowAsync("SELECT inquiry_id, revision, actor, status, note FROM marketing.inquiry_activities"))
            .Should().Equal("a1", 2, "member-1", "contacted", "Called");
        (await RowAsync("SELECT revision, json ->> 'autoSyncHours' FROM marketing.automation_settings"))
            .Should().Equal(1, "6");
        (await RowAsync("SELECT string_agg(link || '=' || draft_id, ' ' ORDER BY link) "
            + "FROM marketing.announced_stories"))
            .Should().Equal("https://blog.test/a/=draft-1 https://blog.test/b/=gone");
        (await RowAsync("SELECT string_agg(id, ' ' ORDER BY id) FROM marketing.metadata"))
            .Should().Equal("brand operations:channel:instagram setting:automation-run");
    }

    [Fact]
    public async Task Rollback_ShouldWriteBackTheDocumentsAnOlderImageReads_WhenTheRowsHadMoved()
    {
        await FillAsync();
        var before = await RowAsync(Metadata);
        var checks = await RowAsync(Checks);
        await ApplyAsync();

        await MarketingMigrations.RollBackAsync(database.ConnectionString, 2);

        (await RowAsync(Metadata)).Should().Equal(before);
        (await RowAsync("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'marketing' "
            + "AND table_name IN ('inquiries', 'inquiry_activities', 'automation_settings', 'announced_stories', "
            + "'write_operations')"))
            .Should().Equal(0L);
        (await RowAsync("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'marketing' "
            + "AND column_name IN ('channel', 'source', 'withdrawn_at')")).Should().Equal(0L);
        (await RowAsync(Checks)).Should().Equal(checks);
    }

    [Fact]
    public async Task Scripts_ShouldRepeatWithoutAChange_WhenRunTwiceOrThereAndBack()
    {
        await FillAsync();
        var old = await RowAsync(Metadata);

        await MarketingMigrations.RunFileAsync(database.ConnectionString, $"{Folder}/Apply.sql");
        var applied = await SnapshotAsync();
        await MarketingMigrations.RunFileAsync(database.ConnectionString, $"{Folder}/Apply.sql");
        (await SnapshotAsync()).Should().Equal(applied);

        await MarketingMigrations.RunFileAsync(database.ConnectionString, $"{Folder}/Rollback.sql");
        await MarketingMigrations.RunFileAsync(database.ConnectionString, $"{Folder}/Rollback.sql");
        (await RowAsync(Metadata)).Should().Equal(old);

        await MarketingMigrations.RunFileAsync(database.ConnectionString, $"{Folder}/Apply.sql");
        (await SnapshotAsync()).Should().Equal(applied);
    }

    [Fact]
    public async Task Apply_ShouldKeepTheOldestPlanAndCancelTheLaterOnes_WhenPlansRepeat()
    {
        await PlanAsync("oldest", "planned");
        await PlanAsync("later", "planned");
        await PlanAsync("latest", "planned");
        await PlanAsync("cancelled", "cancelled");
        await PlanAsync("other-channel", "planned", channel: "x");
        await PlanAsync("other-time", "planned", at: "2026-12-25T10:00:00Z");
        await PlanAsync("other-revision", "planned", revision: 2);

        await ApplyAsync();

        (await RowAsync("SELECT string_agg(id, ' ' ORDER BY id) FROM marketing.schedules WHERE status = 'planned'"))
            .Should().Equal("oldest other-channel other-revision other-time");
        (await RowAsync("SELECT string_agg(id, ' ' ORDER BY id) FROM marketing.schedules WHERE status = 'cancelled' "
            + "AND json ->> 'status' = 'cancelled' AND json ->> 'message' = '" + Reason + "'"))
            .Should().Equal("later latest");
    }

    [Theory]
    [InlineData("queued", "queued")]
    [InlineData("published", "published")]
    public async Task Apply_ShouldKeepThePlanFurthestInDelivery_WhenAnOlderPlanRepeatsIt(string plan, string operation)
    {
        await PlanAsync("older", "planned");
        await PlanAsync("authorized", plan);
        await OperationAsync("authorized", operation);

        await ApplyAsync();

        (await RowAsync("SELECT string_agg(id || '=' || status, ' ' ORDER BY id) FROM marketing.schedules"))
            .Should().Equal($"authorized={plan} older=cancelled");
        (await RowAsync("SELECT status FROM marketing.publication_operations")).Should().Equal(operation);
    }

    [Fact]
    public async Task Apply_ShouldCancelTheAuthorizationToo_WhenItsPlanIsTheRepeat()
    {
        await PlanAsync("first", "queued");
        await OperationAsync("first", "queued");
        await PlanAsync("second", "queued");
        await OperationAsync("second", "queued");

        await ApplyAsync();

        (await RowAsync("SELECT string_agg(schedule_id || '=' || status || '/' || (json ->> 'phase'), ' ' "
            + "ORDER BY schedule_id) FROM marketing.publication_operations"))
            .Should().Equal("first=queued/authorized second=cancelled/cancelled");
    }

    [Fact]
    public async Task Apply_ShouldRefuse_WhenTwoRepeatedPlansStartedDelivery()
    {
        await PlanAsync("one", "published");
        await PlanAsync("two", "unknown");

        await RefusedAsync("plans sharing a draft, channel and time after delivery started: 2 row(s)");
    }

    [Theory]
    [InlineData("INSERT INTO marketing.schedules VALUES ('p', 'd', 1, now(), 'paused', '{\"channel\":\"x\"}')",
        "schedules.status: 1 row(s) outside the vocabulary ('paused')")]
    [InlineData("INSERT INTO marketing.schedules VALUES ('p', 'd', 1, now(), 'planned', '{}')",
        "schedules.json channel: 1 row(s) outside the vocabulary ('(none)')")]
    [InlineData("INSERT INTO marketing.drafts VALUES ('d', 1, NULL, '{\"locale\":\"de\"}')",
        "drafts locale: 1 row(s) outside the vocabulary ('de')")]
    [InlineData("INSERT INTO marketing.drafts VALUES ('d', 1, NULL, '{\"channels\":[\"x\",\"Telegram\"]}')",
        "drafts channels: 1 row(s) outside the vocabulary ('Telegram')")]
    [InlineData("INSERT INTO marketing.metadata VALUES ('setting:automation', '{\"defaultLocale\":\"fr\"}')",
        "automation settings locale: 1 row(s) outside the vocabulary ('fr')")]
    [InlineData("INSERT INTO marketing.metadata VALUES ('setting:automation', '{\"defaultChannels\":\"x\"}')",
        "automation settings whose channels or slots are no list: 1 row(s)")]
    [InlineData("INSERT INTO marketing.metadata VALUES ('setting:automation', '{\"slots\":{\"channel\":\"x\"}}')",
        "automation settings whose channels or slots are no list: 1 row(s)")]
    [InlineData("INSERT INTO marketing.metadata VALUES ('setting:blog-announced', '[\"private-name\"]')",
        "announced stories that are no map of addresses to draft ids: 1 row(s)")]
    [InlineData("INSERT INTO marketing.metadata VALUES ('setting:blog-announced', '{\"private-name\":7}')",
        "announced stories that are no map of addresses to draft ids: 1 row(s)")]
    [InlineData("INSERT INTO marketing.metadata VALUES ('inquiry:x', '{\"id\":\"x\",\"name\":\"private-name\"}')",
        "enquiries without a required field or longer than their column: 1 row(s)")]
    [InlineData("INSERT INTO marketing.metadata VALUES ('inquiry-activity:x:0000000002', "
        + "'{\"revision\":2,\"actor\":\"private-name\",\"status\":\"new\",\"recordedAt\":\"2026-09-29T12:00:00Z\"}')",
        "enquiry activity without its enquiry or a required field, or longer than its column: 1 row(s)")]
    public async Task Apply_ShouldRefuseNamingThePlaceAndCount_WhenARowDoesNotFit(string insert, string problem)
    {
        await RowAsync(insert);

        await RefusedAsync(problem);
    }

    /// <summary>Applies and expects a refusal that names the problem and changes nothing.</summary>
    private async Task RefusedAsync(string problem)
    {
        var (exit, output, error) = await MarketingMigrations.ApplyAsync(database.ConnectionString);

        exit.Should().NotBe(0);
        (output + error).Should().Contain("Marketing rows the new schema cannot hold, nothing changed: ");
        (output + error).Should().Contain(problem).And.NotContain("private-name");
        (await RowAsync("SELECT to_regclass('marketing.inquiries') IS NULL")).Should().Equal(true);
    }

    private async Task ApplyAsync()
    {
        var (exit, output, error) = await MarketingMigrations.ApplyAsync(database.ConnectionString);
        exit.Should().Be(0, output + error);
    }

    /// <summary>Writes one row of everything the migration moves, as an earlier image stored it.</summary>
    private async Task FillAsync()
    {
        await PlanAsync("plan-1", "planned");
        await RowAsync("""
            INSERT INTO marketing.products VALUES ('nimcha', '{"id":"nimcha","sourceRevision":"bundle-7"}'),
                ('abaya', '{"id":"abaya","sourceRevision":"catalogue:abaya:r3"}'),
                ('vest', '{"id":"vest","sourceRevision":"platform:vest:9"}');
            INSERT INTO marketing.metadata VALUES
                ('brand', '{"name":"OCHARO"}'),
                ('operations:channel:instagram', '{"channel":"instagram","revision":1}'),
                ('setting:automation-run', '{"lastFillPlanned":1}'),
                ('setting:automation', '{"slots":[{"id":"s","channel":"telegram","days":[1],"time":"19:00",
                    "enabled":true}],"defaultChannels":["instagram"],"defaultLocale":"uz","autoSyncHours":6}'),
                ('setting:blog-announced', '{"https://blog.test/a/":"draft-1","https://blog.test/b/":"gone"}'),
                ('inquiry:a1', '{"id":"a1","fingerprint":"fp","name":"Жилет","contactMethod":"telegram",
                    "contact":"@reader","message":"Which size?","sourcePath":"/catalogue/","productId":"nimcha",
                    "consent":true,"createdAt":"2026-09-29T07:34:56.123456+00:00","status":"contacted","revision":2,
                    "note":"Called","updatedAt":"2026-09-29T08:00:00+00:00","assignedTo":"Atelier",
                    "followUpAt":"2026-10-01T12:00:00+00:00","nextStep":"Reply"}'),
                ('inquiry:b2', '{"id":"b2","fingerprint":"fp2","name":"Reader","contactMethod":"email",
                    "contact":"reader@example.test","message":"Hello","sourcePath":"/","productId":null,
                    "consent":true,"createdAt":"2026-09-30T07:00:00+00:00","status":"new","revision":1,"note":null}'),
                ('inquiry-activity:a1:0000000002', '{"revision":2,"recordedAt":"2026-09-29T08:00:00+00:00",
                    "actor":"member-1","status":"contacted","note":"Called","assignedTo":"Atelier",
                    "followUpAt":"2026-10-01T12:00:00+00:00","nextStep":"Reply"}');
            """);
    }

    /// <summary>Writes a plan as an earlier image did, in its own transaction, so plans age in call order.</summary>
    private Task PlanAsync(string id, string status, string channel = "telegram", int revision = 1,
        string at = "2026-12-24T10:00:00Z") => RowAsync($$"""
            INSERT INTO marketing.schedules (id, draft_id, draft_revision, scheduled_at, status, json)
            VALUES ('{{id}}', 'draft-1', {{revision}}, '{{at}}', '{{status}}',
                '{"id":"{{id}}","channel":"{{channel}}","status":"{{status}}"}')
            """);

    private Task OperationAsync(string schedule, string status) => RowAsync($$"""
        INSERT INTO marketing.publication_operations (id, schedule_id, provider, connection_id, connection_revision,
            configuration_stamp, status, due_at, attempts, json)
        VALUES ('op-{{schedule}}', '{{schedule}}', 'telegram', 'telegram', 1, 'stamp', '{{status}}',
            '2026-12-24T10:00:00Z', 0, '{"id":"op-{{schedule}}","status":"{{status}}","phase":"authorized"}')
        """);

    /// <summary>Reads what the migration wrote, one text per table.</summary>
    private Task<object?[]> SnapshotAsync() => RowAsync(string.Join(", ", new[]
    {
        "schedules", "products", "inquiries", "inquiry_activities", "automation_settings", "announced_stories",
        "metadata",
    }.Select(table => $"(SELECT string_agg(row::text, E'\\n' ORDER BY row::text) FROM marketing.{table} AS row)")
        .Prepend("SELECT 1")));

    /// <summary>Runs SQL and returns its first row, empty when it answers none.</summary>
    private async Task<object?[]> RowAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return [];
        var row = new object?[reader.FieldCount];
        for (var index = 0; index < row.Length; index++)
            row[index] = reader.IsDBNull(index) ? null : reader.GetValue(index);
        return row;
    }
}
