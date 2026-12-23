using System.Text.Json;
using Npgsql;
using OcharoBlog.Domain.Blog.Constants;
using OcharoBlog.Persistence;

namespace OcharoBlog.Tests.Integration;

/// <summary>What migration <c>003-story-integrity</c> does to the links of a story whose address changed.</summary>
public sealed class StoryAddressMigrationTests
{
    [Fact]
    public async Task Apply_ShouldMoveEveryLinkToTheShortAddress_WhenItShortensOne()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RollBackAsync(database);
            var longSlug = new string('a', 95);
            var shortSlug = longSlug[..KeyBounds.SlugMaxLength];
            await InsertAsync(database, longSlug, new { });
            var story = await InsertAsync(
                database,
                "linking-story",
                new { relatedSlugs = new[] { "other", longSlug, "last" }, textileSlugs = Array.Empty<string>() });
            var guide = await InsertAsync(
                database,
                "linking-guide",
                new { relatedSlugs = new[] { longSlug }, textileSlugs = new[] { longSlug, "cloth" } });
            var other = await InsertAsync(database, "other", new { relatedSlugs = new[] { "last" } });
            await ExecuteAsync(
                database,
                "INSERT INTO blog.site_settings (id, revision, json) VALUES ('site', 4, $1::JSONB)",
                JsonSerializer.Serialize(new { title = "Ocharo", featuredSlug = longSlug }));

            var (exit, output, error) = await BlogDatabase.MigrateAsync(database);

            exit.Should().Be(0, output + error);
            (await LinksAsync(database, story, "relatedSlugs")).Should().Equal("other", shortSlug, "last");
            (await LinksAsync(database, story, "textileSlugs")).Should().BeEmpty();
            (await LinksAsync(database, guide, "relatedSlugs")).Should().Equal(shortSlug);
            (await LinksAsync(database, guide, "textileSlugs")).Should().Equal(shortSlug, "cloth");
            (await ScalarAsync(database, "SELECT revision FROM blog.articles WHERE id = $1", story)).Should().Be(2);
            (await ScalarAsync(database, "SELECT revision FROM blog.articles WHERE id = $1", other)).Should().Be(1);
            (await ScalarAsync(
                database,
                """
                SELECT count(*) FROM blog.article_revisions AS saved
                JOIN blog.articles AS story ON story.id = saved.article_id AND story.revision = saved.revision
                WHERE saved.json = story.json
                """)).Should().Be(4L);
            (await ScalarAsync(database, "SELECT json ->> 'featuredSlug' FROM blog.site_settings"))
                .Should().Be(shortSlug);
            (await ScalarAsync(database, "SELECT revision FROM blog.site_settings")).Should().Be(5);
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    [Fact]
    public async Task Apply_ShouldMoveEveryLinkToTheCurrentAddress_WhenAnEarlierReleaseRenamedTheStory()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RollBackAsync(database);
            var none = Array.Empty<string>();
            var renamed = await InsertAsync(database, "first", new { });
            var cloth = await InsertAsync(database, "first-cloth", new { });
            var story = await InsertAsync(
                database,
                "linking-story",
                new { relatedSlugs = new[] { "other", "first", "third", "unknown" }, textileSlugs = none });
            var guide = await InsertAsync(
                database,
                "linking-guide",
                new { relatedSlugs = new[] { "second" }, textileSlugs = new[] { "first-cloth" } });
            var itself = await InsertAsync(database, "own", new { relatedSlugs = new[] { "own" } });
            var other = await InsertAsync(database, "other", new { relatedSlugs = new[] { "guide" } });
            await RenameAsync(database, renamed, "second");
            await RenameAsync(database, renamed, "third");
            await RenameAsync(database, cloth, "second-cloth");
            await RenameAsync(database, itself, "own-now");
            await ExecuteAsync(
                database,
                "INSERT INTO blog.site_settings (id, revision, json) VALUES ('site', 4, $1::JSONB)",
                JsonSerializer.Serialize(new { title = "Ocharo", featuredSlug = "first" }));

            var (exit, output, error) = await BlogDatabase.MigrateAsync(database);

            exit.Should().Be(0, output + error);
            (await LinksAsync(database, story, "relatedSlugs")).Should().Equal("other", "third", "unknown");
            (await LinksAsync(database, story, "textileSlugs")).Should().BeEmpty();
            (await LinksAsync(database, guide, "relatedSlugs")).Should().Equal("third");
            (await LinksAsync(database, guide, "textileSlugs")).Should().Equal("second-cloth");
            (await LinksAsync(database, itself, "relatedSlugs")).Should().BeEmpty();
            (await ScalarAsync(database, "SELECT revision FROM blog.articles WHERE id = $1", story)).Should().Be(2);
            (await ScalarAsync(database, "SELECT revision FROM blog.articles WHERE id = $1", guide)).Should().Be(2);
            (await ScalarAsync(database, "SELECT revision FROM blog.articles WHERE id = $1", renamed)).Should().Be(3);
            (await ScalarAsync(database, "SELECT revision FROM blog.articles WHERE id = $1", other)).Should().Be(1);
            (await ScalarAsync(
                database,
                """
                SELECT count(*) FROM blog.article_revisions AS saved
                JOIN blog.articles AS story ON story.id = saved.article_id AND story.revision = saved.revision
                WHERE saved.json = story.json
                """)).Should().Be(6L);
            (await ScalarAsync(database, "SELECT json ->> 'featuredSlug' FROM blog.site_settings"))
                .Should().Be("third");
            (await ScalarAsync(database, "SELECT revision FROM blog.site_settings")).Should().Be(5);
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    [Theory]
    [InlineData(63)]
    [InlineData(65)]
    public async Task Apply_ShouldRefuseAndCountIt_WhenACoverHasNoSha256Key(int length)
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RollBackAsync(database);
            var cover = new { mediaSha256 = new string('c', length), alt = "", caption = "" };
            await InsertAsync(database, "covered-story", new { cover });
            await InsertAsync(database, "sound-story", new { cover = new { mediaSha256 = new string('d', 64) } });

            var (exit, output, error) = await BlogDatabase.MigrateAsync(database);

            exit.Should().NotBe(0);
            (output + error).Should().Contain("1 story covers without a SHA-256 key");
            (await ScalarAsync(database, "SELECT to_regclass('blog.article_slugs') IS NULL")).Should().Be(true);
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    [Fact]
    public async Task Rollback_ShouldKeepTheShortAddressAndItsLinks_WhenRunAfterApply()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RollBackAsync(database);
            var longSlug = new string('a', 95);
            var shortSlug = longSlug[..KeyBounds.SlugMaxLength];
            await InsertAsync(database, longSlug, new { });
            var story = await InsertAsync(database, "linking-story", new { relatedSlugs = new[] { longSlug } });
            (await BlogDatabase.MigrateAsync(database)).Exit.Should().Be(0);

            await RollBackAsync(database);
            var links = await LinksAsync(database, story, "relatedSlugs");
            var (exit, output, error) = await BlogDatabase.MigrateAsync(database);

            links.Should().Equal(shortSlug);
            exit.Should().Be(0, output + error);
            (await LinksAsync(database, story, "relatedSlugs")).Should().Equal(shortSlug);
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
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

    private static async Task<Guid> InsertAsync(string database, string slug, object document)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(
            database,
            """
            WITH story AS (
                SELECT $1::UUID AS id, $3::JSONB || jsonb_build_object(
                    'slug', $2::TEXT, 'topic', 'style', 'status', 'published', 'language', 'en') AS json
            ), saved AS (
                INSERT INTO blog.article_revisions (id, article_id, revision, saved_at, summary, json)
                SELECT uuidv7(), id, 1, now(), 'Saved', json FROM story
            )
            INSERT INTO blog.articles (id, slug, topic, status, revision, created_at, updated_at, json)
            SELECT id, $2, 'style', 'published', 1, now(), now(), json FROM story
            """,
            id,
            slug,
            JsonSerializer.Serialize(document));
        return id;
    }

    /// <summary>Renames a story as the release before did: a new revision, and no other row.</summary>
    private static Task RenameAsync(string database, Guid story, string slug)
    {
        return ExecuteAsync(
            database,
            """
            WITH renamed AS (
                UPDATE blog.articles
                SET slug = $2, revision = revision + 1, updated_at = now(),
                    json = jsonb_set(json, '{slug}', to_jsonb($2::TEXT))
                WHERE id = $1
                RETURNING id, revision, json
            )
            INSERT INTO blog.article_revisions (id, article_id, revision, saved_at, summary, json)
            SELECT uuidv7(), id, revision, now(), 'Edited', json FROM renamed
            """,
            story,
            slug);
    }

    private static async Task<string[]> LinksAsync(string database, Guid story, string field)
    {
        return (string[])(await ScalarAsync(
            database,
            """
            SELECT ARRAY(SELECT jsonb_array_elements_text(json -> $2)) FROM blog.articles WHERE id = $1
            """,
            story,
            field))!;
    }

    private static async Task ExecuteAsync(string database, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync();
        await using var command = Command(connection, sql, values);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalarAsync(string database, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync();
        await using var command = Command(connection, sql, values);
        return await command.ExecuteScalarAsync();
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, object[] values)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value });
        return command;
    }
}
