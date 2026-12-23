using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Infrastructure.Blog;
using OcharoBlog.Persistence.Import;

namespace OcharoBlog.Tests.Integration;

public sealed class BlogSeedTests
{
    [Fact]
    public async Task Seed_ShouldLeaveTheBlogEmptyAndSeedItWholeNextTime_WhenABootStopsHalfWay()
    {
        await using var harness = new BlogHarness(seed: false);
        _ = harness.Client();
        var repository = harness.Get<IBlogRepository>();
        var media = new BreakingMediaStore(harness.Get<IMediaStore>(), failsAt: 3);

        await FluentActions.Awaiting(() => SeedAsync(harness, media)).Should().ThrowAsync<IOException>();
        var topicsAfterFailure = await repository.GetTopicsAsync(CancellationToken.None);
        var storiesAfterFailure = await repository.GetArticlesAsync(CancellationToken.None);
        var seeded = await SeedAsync(harness, media);
        var again = await SeedAsync(harness, media);
        var topics = await repository.GetTopicsAsync(CancellationToken.None);
        var stories = await repository.GetArticlesAsync(CancellationToken.None);
        var settings = await harness.Get<SiteSettingsService>().GetAsync(CancellationToken.None);

        topicsAfterFailure.Should().BeEmpty();
        storiesAfterFailure.Should().BeEmpty();
        seeded.Should().BePositive();
        again.Should().Be(0);
        stories.Should().HaveCount(seeded).And.OnlyContain(story => story.Status == ArticleStatus.Published);
        topics.Should().NotBeEmpty().And.OnlyContain(topic => topic.Revision == 1);
        settings.Revision.Should().Be(1);
        settings.Settings.LogoSha256.Should().NotBeNull();
        settings.Settings.FeaturedSlug.Should().NotBeNull();
    }

    [Fact]
    public async Task InsertSeed_ShouldStoreNothing_WhenOneOfItsStoriesIsRefused()
    {
        await using var harness = new BlogHarness();
        _ = harness.Client();
        var repository = harness.Get<IBlogRepository>();
        var held = (await repository.GetArticlesAsync(CancellationToken.None))[0];
        var settings = await harness.Get<SiteSettingsService>().GetAsync(CancellationToken.None);
        var now = harness.Clock.GetUtcNow();
        var document = BlogJson.Read<ArticleDocument>(held.Json);
        var topic = new TopicDocument("fresh", "Fresh", "Fresh", "", 9);
        var seed = new BlogSeedModel(
            [new TopicRecord { Key = "fresh", SortOrder = 9, Json = BlogJson.Write(topic) }],
            [
                ArticleService.ToRecord(Guid.NewGuid(), document with { Slug = "a-fresh-story" }, 1, now, now),
                ArticleService.ToRecord(Guid.NewGuid(), document, 1, now, now),
            ],
            "Imported",
            new SiteSettingsRecord
            {
                Id = SiteSettingsService.SettingsId,
                Json = BlogJson.Write(settings.Settings with { Title = "Overwritten" }),
            },
            settings.Revision);

        var refusal = Refusals.Of(await repository.InsertSeedAsync(seed, CancellationToken.None));
        var after = harness.Get<IBlogRepository>();
        var topicExists = await after.HasTopicAsync("fresh", CancellationToken.None);
        var story = await after.FindArticleBySlugAsync("a-fresh-story", CancellationToken.None);
        var kept = await harness.Get<SiteSettingsService>().GetAsync(CancellationToken.None);

        Refusals.Status(refusal).Should().Be(409);
        topicExists.Should().BeFalse();
        story.Should().BeNull();
        kept.Revision.Should().Be(settings.Revision);
        kept.Settings.Title.Should().NotBe("Overwritten");
    }

    private static Task<int> SeedAsync(BlogHarness harness, IMediaStore media)
    {
        var options = new BlogOptions
        {
            SeedFile = "SeedData/journal-seed.json",
            SeedAssetRoot = Path.Combine(harness.Root, "assets"),
        };
        var seeder = new BlogSeeder(
            harness.Get<IBlogRepository>(),
            media,
            harness.Get<SiteSettingsService>(),
            Options.Create(options),
            harness.Clock,
            harness.Get<SqliteImportGate>(),
            NullLogger<BlogSeeder>.Instance);
        return seeder.SeedIfEmptyAsync(
            harness.Get<IHostEnvironment>().ContentRootPath,
            CancellationToken.None);
    }

    /// <summary>Stores images in <paramref name="inner"/>, except that one call loses the disk.</summary>
    private sealed class BreakingMediaStore(IMediaStore inner, int failsAt) : IMediaStore
    {
        private int calls;

        public Task<Result<MediaBlobRecord>> StoreAsync(byte[] bytes, string fileName, CancellationToken ct)
        {
            return ++calls == failsAt
                ? throw new IOException("The disk went away.")
                : inner.StoreAsync(bytes, fileName, ct);
        }

        public Task<Result<MediaBlobRecord>> StoreEditedAsync(
            byte[] bytes,
            string fileName,
            MediaEditRecord edit,
            CancellationToken ct)
        {
            return inner.StoreEditedAsync(bytes, fileName, edit, ct);
        }

        public Task<MediaContent?> OpenAsync(string sha256, int? width, CancellationToken ct)
        {
            return inner.OpenAsync(sha256, width, ct);
        }

        public Task<Stream?> ReadAsync(MediaBlobRecord record, int? width, CancellationToken ct)
        {
            return inner.ReadAsync(record, width, ct);
        }

        public Task<MediaBlobRecord?> ReferenceAsync(
            string sha256,
            string fileId,
            string fileName,
            CancellationToken ct)
        {
            return inner.ReferenceAsync(sha256, fileId, fileName, ct);
        }
    }
}
