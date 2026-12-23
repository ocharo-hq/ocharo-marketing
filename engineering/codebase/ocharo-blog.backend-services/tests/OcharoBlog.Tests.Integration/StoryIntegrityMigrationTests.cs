using Npgsql;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Domain.Blog.Constants;
using OcharoBlog.Persistence;

namespace OcharoBlog.Tests.Integration;

/// <summary>Migration <c>003-story-integrity</c> over the rows earlier releases could leave.</summary>
public sealed class StoryIntegrityMigrationTests
{
    private const string Migration = "003-story-integrity";

    [Fact]
    public async Task Apply_ShouldCorrectTheRowsAndDropNone_WhenEarlierReleasesLeftBadOnes()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RollBackAsync(database);
            var longSlug = new string('a', 95);
            var overlong = await InsertAsync(database, longSlug, "style", ArticleStatus.Published);
            var orphan = await InsertAsync(database, "orphan-topic", "gone", ArticleStatus.Draft);
            await InsertAsync(database, "archived-topic", "gone-too", ArticleStatus.Archived);
            var live = await InsertAsync(database, "live-edition", "style", ArticleStatus.Published, "uz", "group");
            var extra = await InsertAsync(database, "extra-edition", "style", ArticleStatus.Draft, "uz", "group");
            var renamed = await InsertAsync(database, "new-address", "style", ArticleStatus.Published, revision: 2);
            await InsertRevisionAsync(database, renamed, 1, "old-address");
            await ExecuteAsync(
                database,
                """
                INSERT INTO blog.media_blobs (sha256, file_name, content_type, byte_length, blob_path, stored_at)
                VALUES (repeat('a', 64), repeat('n', 200), 'image/png', 1, '', now())
                """);

            var (exit, output, error) = await BlogDatabase.MigrateAsync(database);

            exit.Should().Be(0, output + error);
            (await ScalarAsync(database, "SELECT count(*) FROM blog.articles")).Should().Be(6L);
            (await ScalarAsync(database, "SELECT string_agg(key, ',' ORDER BY key) FROM blog.topics"))
                .Should().Be("gone,style");
            (await ScalarAsync(database, "SELECT topic FROM blog.articles WHERE id = $1", orphan)).Should().Be("gone");
            (await ScalarAsync(database, "SELECT slug FROM blog.articles WHERE id = $1", overlong))
                .Should().Be(longSlug[..KeyBounds.SlugMaxLength]);
            (await ScalarAsync(database, "SELECT json ->> 'slug' FROM blog.articles WHERE id = $1", overlong))
                .Should().Be(longSlug[..KeyBounds.SlugMaxLength]);
            (await ScalarAsync(database, "SELECT article_id FROM blog.article_slugs WHERE slug = $1", longSlug))
                .Should().Be(overlong);
            (await ScalarAsync(database, "SELECT article_id FROM blog.article_slugs WHERE slug = 'old-address'"))
                .Should().Be(renamed);
            (await ScalarAsync(database, "SELECT translation_key FROM blog.articles WHERE id = $1", live))
                .Should().Be("group");
            (await ScalarAsync(database, "SELECT translation_key FROM blog.articles WHERE id = $1", extra))
                .Should().Be(DBNull.Value);
            (await ScalarAsync(database, "SELECT count(*) FROM blog.article_revisions WHERE article_id = $1", extra))
                .Should().Be(2L);
            (await ScalarAsync(database, "SELECT file_name FROM blog.media_blobs")).Should().Be("image");
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    [Fact]
    public async Task Apply_ShouldRefuseAndChangeNothing_WhenAStatusIsUnknown()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RollBackAsync(database);
            var story = await InsertAsync(database, new string('a', 95), "gone", "hidden");

            var (exit, _, _) = await BlogDatabase.MigrateAsync(database);

            exit.Should().NotBe(0);
            (await ScalarAsync(database, "SELECT status FROM blog.articles WHERE id = $1", story))
                .Should().Be("hidden");
            (await ScalarAsync(database, "SELECT char_length(slug) FROM blog.articles WHERE id = $1", story))
                .Should().Be(95);
            (await ScalarAsync(database, "SELECT count(*) FROM blog.topics")).Should().Be(0L);
            (await ScalarAsync(database, "SELECT to_regclass('blog.article_slugs') IS NULL")).Should().Be(true);
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    [Fact]
    public async Task Scripts_ShouldChangeNothingMore_WhenEachRunsTwice()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            var applied = await ShapeAsync(database);
            await ExecuteAsync(database, Script("Apply"));
            var reapplied = await ShapeAsync(database);
            await ExecuteAsync(database, Script("Rollback"));
            var rolledBack = await ShapeAsync(database);
            await ExecuteAsync(database, Script("Rollback"));
            var rolledBackAgain = await ShapeAsync(database);
            await ExecuteAsync(database, Script("Apply"));
            var restored = await ShapeAsync(database);

            reapplied.Should().Be(applied);
            applied.Should().Contain("adopt_earlier_renames");
            rolledBack.Should().NotBe(applied).And.NotContain("adopt_earlier_renames");
            rolledBackAgain.Should().Be(rolledBack);
            restored.Should().Be(applied);
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    [Fact]
    public async Task Checks_ShouldHoldTheBoundsOfTheCode_WhenApplied()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            var slug = await CheckAsync(database, "ck_articles_slug_length");
            var topic = await CheckAsync(database, "ck_articles_topic_length");
            var key = await CheckAsync(database, "ck_topics_key_length");
            var sha256 = await CheckAsync(database, "ck_media_blobs_sha256_length");
            var fileName = await CheckAsync(database, "ck_media_blobs_file_name_length");
            var status = await CheckAsync(database, "ck_articles_status");
            var translationKey = await ScalarAsync(
                database,
                """
                SELECT character_maximum_length::INTEGER FROM information_schema.columns
                WHERE table_schema = 'blog' AND table_name = 'articles' AND column_name = 'translation_key'
                """);

            slug.Should().Contain($"<= {KeyBounds.SlugMaxLength})");
            topic.Should().Contain($"<= {KeyBounds.TopicKeyMaxLength})");
            key.Should().Contain($"<= {KeyBounds.TopicKeyMaxLength})");
            sha256.Should().Contain($"= {KeyBounds.Sha256Length})");
            fileName.Should().Contain($"<= {KeyBounds.FileNameMaxLength})");
            status.Should().ContainAll(ArticleStatus.All.Select(name => $"'{name}'"));
            translationKey.Should().Be(KeyBounds.TranslationKeyMaxLength);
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

    private static async Task<Guid> InsertAsync(
        string database,
        string slug,
        string topic,
        string status,
        string language = "en",
        string? translationKey = null,
        int revision = 1)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(
            database,
            """
            INSERT INTO blog.articles (id, slug, topic, status, revision, created_at, updated_at, json)
            VALUES ($1, $2, $3, $4, $5, now(), now(), jsonb_build_object(
                'slug', $2, 'topic', $3, 'status', $4, 'language', $6::TEXT, 'translationKey', $7::TEXT))
            """,
            id,
            slug,
            topic,
            status,
            revision,
            language,
            translationKey ?? (object)DBNull.Value);
        await InsertRevisionAsync(database, id, revision, slug);
        return id;
    }

    private static Task InsertRevisionAsync(string database, Guid story, int revision, string slug)
    {
        return ExecuteAsync(
            database,
            """
            INSERT INTO blog.article_revisions (id, article_id, revision, saved_at, summary, json)
            VALUES (uuidv7(), $1, $2, now(), 'Saved', jsonb_build_object('slug', $3::TEXT))
            """,
            story,
            revision,
            slug);
    }

    private static string Script(string direction)
    {
        var name = $"Migrations/{Migration}/{direction}.sql";
        using var stream = typeof(OcharoBlogDbContext).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("{{schema}}", BlogSchema.Name, StringComparison.Ordinal);
    }

    /// <summary>Returns every column, constraint, index and function of the schema as one text.</summary>
    private static async Task<string> ShapeAsync(string database)
    {
        return (string)(await ScalarAsync(
            database,
            """
            SELECT string_agg(line, E'\n' ORDER BY line)
            FROM (
                SELECT concat_ws(' ', table_name, column_name, data_type, is_nullable, column_default,
                    generation_expression) AS line
                FROM information_schema.columns
                WHERE table_schema = 'blog'
                UNION ALL
                SELECT concat_ws(' ', conrelid::REGCLASS, conname, convalidated, pg_get_constraintdef(oid))
                FROM pg_constraint
                WHERE connamespace = 'blog'::REGNAMESPACE
                UNION ALL
                SELECT indexdef FROM pg_indexes WHERE schemaname = 'blog'
                UNION ALL
                SELECT pg_get_functiondef(oid) FROM pg_proc WHERE pronamespace = 'blog'::REGNAMESPACE
            ) AS shape
            """))!;
    }

    private static async Task<string> CheckAsync(string database, string constraint)
    {
        return (string)(await ScalarAsync(
            database,
            "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = $1",
            constraint))!;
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
