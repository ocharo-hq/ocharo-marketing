using System.Diagnostics;
using Npgsql;
using OcharoBlog.Persistence;

namespace OcharoBlog.Tests.Integration;

/// <summary>Migration <c>003-story-integrity</c> beside a release that still saves and reads pages.</summary>
public sealed class StoryMigrationLockTests
{
    private const int Rounds = 7;

    private const string Revision =
        """
        INSERT INTO blog.article_revisions (id, article_id, revision, saved_at, summary, json)
        VALUES (uuidv7(), '0193a1b0-0000-7000-8000-000000000001', 1, now(), 'Created', '{}')
        """;

    /// <summary>The tables a page reads, in more than one order, as its queries take them.</summary>
    private static readonly string[] Pages =
    [
        "SELECT count(*) FROM blog.articles JOIN blog.topics ON topics.key = articles.topic",
        "SELECT count(*) FROM blog.topics JOIN blog.articles ON topics.key = articles.topic",
        "SELECT count(*) FROM blog.site_settings CROSS JOIN blog.articles",
        "SELECT count(*) FROM blog.media_blobs CROSS JOIN blog.articles",
        "SELECT count(*) FROM blog.article_revisions JOIN blog.articles ON articles.id = article_revisions.article_id",
    ];

    [Fact]
    public async Task Migrate_ShouldFailNoReadAndNoSave_WhenAStoryIsBeingSaved()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RollBackAsync(database);
            await ExecuteAsync(
                database,
                """
                INSERT INTO blog.topics (key, sort_order, json) VALUES ('style', 0, '{"key": "style"}');
                INSERT INTO blog.site_settings (id, revision, json) VALUES ('site', 1, '{}');
                INSERT INTO blog.articles (id, slug, topic, status, revision, created_at, updated_at, json)
                SELECT uuidv7(), 'story-' || place, 'style', 'published', 1, now(), now(),
                    jsonb_build_object('slug', 'story-' || place, 'language', 'en')
                FROM generate_series(1, 60) AS place;
                """);
            using var stop = new CancellationTokenSource();
            var readers = Pages.SelectMany(page => new[] { page, page })
                .Select(page => Task.Run(() => ReadAsync(database, page, stop.Token)))
                .ToList();
            var slowest = TimeSpan.Zero;

            for (var round = 1; round <= Rounds; round++)
            {
                var save = Task.Run(() => SaveAsync(database, round));
                await Task.Delay(50);
                var (exit, output, error) = await BlogDatabase.MigrateAsync(database);

                exit.Should().Be(0, $"round {round}: {output}{error}");
                await save;
                await RollBackAsync(database);
            }

            await stop.CancelAsync();
            foreach (var reader in readers)
            {
                var (reads, longest) = await reader;
                reads.Should().BePositive();
                if (longest > slowest) slowest = longest;
            }

            slowest.Should().BeLessThan(TimeSpan.FromSeconds(5));
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    [Fact]
    public async Task Migrate_ShouldGiveUpAsBusy_WhenATableStaysHeld()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RollBackAsync(database);
            await using var connection = new NpgsqlConnection(database);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using (var command = new NpgsqlCommand("SELECT count(*) FROM blog.topics", connection))
                await command.ExecuteScalarAsync();

            var (exit, output, error) = await BlogDatabase.MigrateAsync(database);

            exit.Should().Be(3, output + error);
            await transaction.RollbackAsync();
            (await BlogDatabase.MigrateAsync(database)).Exit.Should().Be(0);
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    [Fact]
    public async Task Schema_ShouldTakeARevisionAheadOfItsStory_WhenTheyCommitTogether()
    {
        // As v0.1.18 creates a story while the migrated schema waits for the next release.
        var database = await BlogDatabase.CreateAsync();
        try
        {
            var orphan = await Record.ExceptionAsync(() => ExecuteAsync(database, Revision));
            await ExecuteAsync(
                database,
                $$"""
                INSERT INTO blog.topics (key, sort_order, json) VALUES ('style', 0, '{"key": "style"}');
                {{Revision}};
                INSERT INTO blog.articles (id, slug, topic, status, revision, created_at, updated_at, json)
                VALUES ('0193a1b0-0000-7000-8000-000000000001', 'story', 'style', 'draft', 1, now(), now(), '{}');
                """);

            orphan.Should().BeOfType<PostgresException>()
                .Which.ConstraintName.Should().Be("fk_article_revisions_article_id");
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    /// <summary>Reads one page until stopped and returns how many reads answered and the longest one's time.</summary>
    private static async Task<(int Reads, TimeSpan Longest)> ReadAsync(
        string database,
        string sql,
        CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(CancellationToken.None);
        var (reads, longest) = (0, TimeSpan.Zero);
        while (!ct.IsCancellationRequested)
        {
            var started = Stopwatch.GetTimestamp();
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteScalarAsync(CancellationToken.None);
            var elapsed = Stopwatch.GetElapsedTime(started);
            if (elapsed > longest) longest = elapsed;
            reads++;
        }

        return (reads, longest);
    }

    /// <summary>Saves a story as the release before does, with a pause inside its transaction.</summary>
    private static async Task SaveAsync(string database, int round)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var sql in new[]
        {
            "SELECT count(*) FROM blog.topics",
            $"UPDATE blog.articles SET revision = revision + 1, updated_at = now() WHERE slug = 'story-{round}'",
            """
            INSERT INTO blog.article_revisions (id, article_id, revision, saved_at, summary, json)
            SELECT uuidv7(), id, revision, now(), 'Saved', json FROM blog.articles AS story
            WHERE story.updated_at = now()
            """,
            "UPDATE blog.site_settings SET revision = revision + 1",
        })
        {
            await using var command = new NpgsqlCommand(sql, connection);
            (await command.ExecuteNonQueryAsync()).Should().NotBe(0);
            await Task.Delay(300);
        }

        await transaction.CommitAsync();
    }

    private static async Task RollBackAsync(string database)
    {
        var name = new NpgsqlConnectionStringBuilder(database).Database!;
        var (exit, output, error) = await BlogDatabase.MigrateAsync(
            database,
            "rollback",
            "--to",
            "2",
            "--set",
            BlogSchema.MigrationSet,
            "--confirm",
            name);
        exit.Should().Be(0, output + error);
    }

    private static async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
