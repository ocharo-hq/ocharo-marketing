using System.Net;
using Microsoft.EntityFrameworkCore;
using OcharoBlog.Application.Blog;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Domain.Blog.Constants;
using OcharoBlog.Persistence;

namespace OcharoBlog.Tests.E2E;

/// <summary>What the import makes of rows an earlier release could write and the schema now refuses.</summary>
public sealed class SqliteImportCorrectionTests
{
    private const string LostTopic = "a-topic-since-deleted";
    private static readonly string LongSlug = new('a', 95);
    private static readonly string LongName = new('n', 200);

    [Fact]
    public async Task Import_ShouldCorrectTheRowsAsTheMigrationDoes_WhenTheStoreHoldsBadOnes()
    {
        await using var harness = new BlogHarness();
        var rows = await BadRowsAsync();
        LegacyStore.Write(harness.StorePath, rows);

        var run = await SqliteImportRun.RunAsync(harness);

        run.Exit.Should().Be(0, run.Error);
        run.Result.GetProperty("outcome").GetString().Should().Be("imported");
        run.Result.GetProperty("tables").EnumerateArray()
            .Should().AllSatisfy(table => table.GetProperty("matches").GetBoolean().Should().BeTrue());
        var db = harness.Get<OcharoBlogDbContext>();
        (await db.Articles.CountAsync()).Should().Be(rows.Articles.Count);
        (await db.Topics.AnyAsync(topic => topic.Key == LostTopic)).Should().BeTrue();
        var shortened = await db.Articles.AsNoTracking()
            .SingleAsync(story => story.Slug == LongSlug.Substring(0, KeyBounds.SlugMaxLength));
        BlogJson.Read<ArticleDocument>(shortened.Json).Slug.Should().Be(shortened.Slug);
        (await db.Articles.AsNoTracking().ToListAsync())
            .Count(story => BlogJson.Read<ArticleDocument>(story.Json).TranslationKey == "pair")
            .Should().Be(1);
        (await db.MediaBlobs.CountAsync(image => image.FileName == "image")).Should().Be(1);
        var linking = await db.Articles.AsNoTracking().SingleAsync(story => story.Slug == "linking-story");
        BlogJson.Read<ArticleDocument>(linking.Json).RelatedSlugs.Should().Equal("renamed-to", shortened.Slug);
        BlogJson.Read<SiteSettings>((await db.Settings.AsNoTracking().SingleAsync()).Json).FeaturedSlug
            .Should().Be("renamed-to");
        run.Error.Should().ContainAll(LostTopic, LongSlug, "second-edition", "linking-story", rows.Media[2].Sha256);
        run.Result.GetRawText().Should().NotContainAny(LostTopic, LongSlug, "second-edition");

        using var anonymous = harness.Anonymous();
        var former = await anonymous.GetAsync("/journal/renamed-from/");
        former.StatusCode.Should().Be(HttpStatusCode.MovedPermanently);
        former.Headers.Location!.ToString().Should().EndWith("/journal/renamed-to/");
        (await anonymous.GetAsync("/journal/renamed-to/")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Import_ShouldRetireTheStore_WhenARerunMeetsTheRowsItCorrected()
    {
        await using var harness = new BlogHarness(seed: false);
        LegacyStore.Write(harness.StorePath, await BadRowsAsync());
        var kept = Path.Combine(harness.Root, "kept.db");
        File.Copy(harness.StorePath, kept);
        (await SqliteImportRun.RunAsync(harness)).Exit.Should().Be(0);
        File.Copy(kept, harness.StorePath);

        var rerun = await SqliteImportRun.RunAsync(harness, at: DateTimeOffset.UtcNow.AddMinutes(1));

        rerun.Exit.Should().Be(0, rerun.Error);
        rerun.Result.GetProperty("outcome").GetString().Should().Be("already-imported");
        File.Exists(harness.StorePath).Should().BeFalse();
    }

    [Fact]
    public async Task Import_ShouldKeepTheStore_WhenItTookAnEditAfterItsImport()
    {
        await using var harness = new BlogHarness(seed: false);
        var rows = await BadRowsAsync();
        LegacyStore.Write(harness.StorePath, rows);
        (await SqliteImportRun.RunAsync(harness)).Exit.Should().Be(0);
        var story = rows.Articles.Single(row => row.Slug == LongSlug);
        var edited = Story(LongSlug, "style") with { Title = "Edited in the old release" };
        LegacyStore.Write(harness.StorePath, rows with
        {
            Articles = [.. rows.Articles.Where(row => row.Id != story.Id), Record(story.Id, edited, 2)],
            Revisions = [.. rows.Revisions, Saved(story.Id, edited, 2)],
        });

        var rerun = await SqliteImportRun.RunAsync(harness);

        rerun.Exit.Should().Be(1);
        rerun.Result.GetProperty("outcome").GetString().Should().Be("refused");
        File.Exists(harness.StorePath).Should().BeTrue();
    }

    [Fact]
    public async Task Import_ShouldCorrectAndRollBack_WhenRunDry()
    {
        await using var harness = new BlogHarness(seed: false);
        LegacyStore.Write(harness.StorePath, await BadRowsAsync());

        var run = await SqliteImportRun.RunAsync(harness, ["--dry-run"]);

        run.Exit.Should().Be(0, run.Error);
        run.Result.GetProperty("outcome").GetString().Should().Be("verified");
        run.Error.Should().Contain(LostTopic);
        var db = harness.Get<OcharoBlogDbContext>();
        (await db.Articles.CountAsync()).Should().Be(0);
        (await db.ArticleSlugs.CountAsync()).Should().Be(0);
        File.Exists(harness.StorePath).Should().BeTrue();
    }

    [Fact]
    public async Task Import_ShouldCountWhatNoRuleCorrects_WhenAStatusIsUnknown()
    {
        await using var harness = new BlogHarness(seed: false);
        var rows = await LegacyStore.JournalAsync();
        var hidden = Story("hidden-story", "style") with { Status = "hidden" };
        var id = Guid.CreateVersion7();
        LegacyStore.Write(harness.StorePath, rows with
        {
            Articles = [.. rows.Articles, Record(id, hidden, 1)],
            Revisions = [.. rows.Revisions, Saved(id, hidden, 1)],
        });

        var run = await SqliteImportRun.RunAsync(harness);

        run.Exit.Should().Be(2);
        run.Result.GetProperty("outcome").GetString().Should().Be("failed");
        run.Result.GetProperty("reason").GetString().Should().Contain("1 stories of unknown status");
        (await harness.Get<OcharoBlogDbContext>().Articles.CountAsync()).Should().Be(0);
        File.Exists(harness.StorePath).Should().BeTrue();
    }

    /// <summary>The journal, with one row of each kind an earlier release could write and the schema refuses.</summary>
    private static async Task<LegacyStore.Rows> BadRowsAsync()
    {
        var rows = await LegacyStore.JournalAsync();
        var stories = new List<ArticleRecord>();
        var revisions = new List<ArticleRevisionRecord>();
        void Add(ArticleDocument document, int revision = 1, ArticleDocument? before = null)
        {
            var id = Guid.CreateVersion7();
            stories.Add(Record(id, document, revision));
            if (before is not null) revisions.Add(Saved(id, before, revision - 1));
            revisions.Add(Saved(id, document, revision));
        }

        Add(Story(LongSlug, "style"));
        Add(Story("lost-topic", LostTopic));
        Add(Story("first-edition", "style") with { TranslationKey = "pair", Language = "uz" });
        Add(Story("second-edition", "style") with
        {
            TranslationKey = "pair",
            Language = "uz",
            Status = ArticleStatus.Draft,
            PublishedAt = null,
        });
        Add(Story("renamed-to", "style"), 2, Story("renamed-from", "style"));
        Add(Story("linking-story", "style") with { RelatedSlugs = ["renamed-from", LongSlug] });
        var settings = rows.Settings.Select(row => new SiteSettingsRecord
        {
            Id = row.Id,
            Revision = row.Revision,
            Json = BlogJson.Write(BlogJson.Read<SiteSettings>(row.Json) with { FeaturedSlug = "renamed-from" }),
        });
        var media = rows.Media.Select((image, index) => index == 2 ? Named(image) : image).ToList();
        return rows with
        {
            Articles = [.. rows.Articles, .. stories],
            Revisions = [.. rows.Revisions, .. revisions],
            Settings = [.. settings],
            Media = media,
        };
    }

    private static ArticleDocument Story(string slug, string topic)
    {
        var journal = LegacyStore.JournalAsync().GetAwaiter().GetResult();
        var source = journal.Articles.First(row => row.Status == ArticleStatus.Published);
        return BlogJson.Read<ArticleDocument>(source.Json) with
        {
            Slug = slug, Topic = topic, Title = $"Story {slug[..5]}", TranslationKey = null, RelatedSlugs = [],
        };
    }

    private static ArticleRecord Record(Guid id, ArticleDocument document, int revision) =>
        ArticleService.ToRecord(id, document, revision, LegacyStore.ScheduledAt, LegacyStore.ScheduledAt);

    private static ArticleRevisionRecord Saved(Guid id, ArticleDocument document, int revision)
    {
        var record = Record(id, document, revision);
        return new ArticleRevisionRecord
        {
            Id = Guid.CreateVersion7(), ArticleId = id, Revision = revision, SavedAt = record.UpdatedAt,
            Summary = "Saved", Json = record.Json,
        };
    }

    private static MediaBlobRecord Named(MediaBlobRecord image) => new()
    {
        Sha256 = image.Sha256, FileName = LongName, ContentType = image.ContentType, ByteLength = image.ByteLength,
        BlobPath = image.BlobPath, PreviewPath = image.PreviewPath, Width = image.Width, Height = image.Height,
        StoredAt = image.StoredAt, FileId = image.FileId,
    };
}
