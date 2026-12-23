using Npgsql;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.Integration;

/// <summary>Renames the release before made on the migrated schema, before this one replaced it.</summary>
public sealed class EarlierRenameTests
{
    [Fact]
    public async Task Start_ShouldTakeOverTheAddressAndItsLinks_WhenTheReleaseBeforeRenamedAStory()
    {
        await using var harness = new BlogHarness(seed: false);
        await ExecuteAsync(
            harness.Database,
            """
            INSERT INTO blog.topics (key, sort_order, json) VALUES ('style', 0, '{"key": "style"}');
            INSERT INTO blog.site_settings (id, revision, json) VALUES ('site', 3, '{"featuredSlug": "first"}')
            """);
        var story = await InsertAsync(harness.Database, "first");
        var linking = await InsertAsync(harness.Database, "linking", related: "first");
        await RenameAsync(harness.Database, story, "second");

        // The harness starts its host on the first use of a service.
        var repository = harness.Get<IBlogRepository>();
        var former = await repository.FindPublishedArticleByFormerSlugAsync("first", CancellationToken.None);
        var linked = (await harness.Get<ArticleService>().GetAsync(linking, CancellationToken.None)).ValueOrThrow();
        var site = await harness.Get<SiteSettingsService>().GetAsync(CancellationToken.None);

        (former?.Id).Should().Be(story);
        (former?.Slug).Should().Be("second");
        linked.Document.RelatedSlugs.Should().Equal("second");
        linked.Revision.Should().Be(2);
        site.Settings.FeaturedSlug.Should().Be("second");
        site.Revision.Should().Be(4);
    }

    [Fact]
    public async Task Adopt_ShouldChangeNothing_WhenItRunsAgain()
    {
        await using var harness = new BlogHarness(seed: false);
        await ExecuteAsync(
            harness.Database,
            "INSERT INTO blog.topics (key, sort_order, json) VALUES ('style', 0, '{\"key\": \"style\"}')");
        var story = await InsertAsync(harness.Database, "first");
        var linking = await InsertAsync(harness.Database, "linking", related: "first");
        var repository = harness.Get<IBlogRepository>();
        await RenameAsync(harness.Database, story, "second");

        var first = await repository.AdoptEarlierRenamesAsync(CancellationToken.None);
        var again = await repository.AdoptEarlierRenamesAsync(CancellationToken.None);

        first.Should().Be(2, "the former address and the story that links it");
        again.Should().Be(0);
        (await harness.Get<ArticleService>().GetAsync(linking, CancellationToken.None))
            .ValueOrThrow().Revision.Should().Be(2);
    }

    [Fact]
    public async Task Adopt_ShouldLeaveTheAddressToItsStory_WhenAnotherTookItAfterTheRename()
    {
        await using var harness = new BlogHarness(seed: false);
        await ExecuteAsync(
            harness.Database,
            "INSERT INTO blog.topics (key, sort_order, json) VALUES ('style', 0, '{\"key\": \"style\"}')");
        var renamed = await InsertAsync(harness.Database, "first");
        await RenameAsync(harness.Database, renamed, "second");
        var taker = await InsertAsync(harness.Database, "first");
        var linking = await InsertAsync(harness.Database, "linking", related: "first");

        var repository = harness.Get<IBlogRepository>();
        var holder = await repository.GetArticlesBySlugAsync(["first"], CancellationToken.None);

        holder["first"].Id.Should().Be(taker);
        (await repository.FindPublishedArticleByFormerSlugAsync("first", CancellationToken.None)).Should().BeNull();
        (await harness.Get<ArticleService>().GetAsync(linking, CancellationToken.None))
            .ValueOrThrow().Document.RelatedSlugs.Should().Equal("first");
    }

    private static async Task<Guid> InsertAsync(string database, string slug, string? related = null)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(
            database,
            """
            WITH story AS (
                INSERT INTO blog.articles
                    (id, slug, topic, status, published_at, revision, created_at, updated_at, json)
                VALUES ($1, $2, 'style', 'published', now(), 1, now(), now(), jsonb_build_object(
                    'slug', $2::TEXT, 'topic', 'style', 'status', 'published', 'language', 'en', 'title', $2::TEXT,
                    'relatedSlugs', to_jsonb(array_remove(ARRAY[$3::TEXT], NULL))))
                RETURNING id, revision, updated_at, json
            )
            INSERT INTO blog.article_revisions (id, article_id, revision, saved_at, summary, json)
            SELECT uuidv7(), id, revision, updated_at, 'Created', json FROM story
            """,
            id,
            slug,
            related ?? (object)DBNull.Value);
        return id;
    }

    /// <summary>Renames a story as v0.1.18 does: a new revision, and no other row.</summary>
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
                RETURNING id, revision, updated_at, json
            )
            INSERT INTO blog.article_revisions (id, article_id, revision, saved_at, summary, json)
            SELECT uuidv7(), id, revision, updated_at, 'Edited', json FROM renamed
            """,
            story,
            slug);
    }

    private static async Task ExecuteAsync(string database, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value });
        await command.ExecuteNonQueryAsync();
    }
}
