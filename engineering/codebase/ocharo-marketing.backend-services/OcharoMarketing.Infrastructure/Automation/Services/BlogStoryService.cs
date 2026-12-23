using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Automation.Repositories;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Posts.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Automation.Services;

/// <summary>Reads published Ocharo Blog stories (RSS) and turns one into a draft post that links back to it.</summary>
public sealed class BlogStoryService(
    IAutomationRepository repository,
    IProductRepository products,
    MarketingService marketing,
    HttpClient http,
    IOptions<MarketingOptions> options)
{
    public async Task<BlogStoryModel[]> ListAsync(CancellationToken ct)
    {
        var origin = options.Value.BlogBaseUrl?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(origin))
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.NotConfigured,
                "The Blog address is not set (Marketing:BlogBaseUrl)."));
        XDocument feed;
        try
        {
            // Read whole first, so the client's timeout covers the body too: a parser that waits takes no token.
            using var body = new MemoryStream(await http.GetByteArrayAsync($"{origin}/feed.xml", ct), false);
            feed = await XDocument.LoadAsync(body, LoadOptions.None, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested
            && exception is HttpRequestException or OperationCanceledException or IOException or XmlException)
        {
            throw new AppException(
                MarketingErrors.Refused(
                    $"Ocharo Blog could not be read at {origin}. Check that it is running."));
        }

        var announced = await repository.GetAnnouncedStoriesAsync(ct);
        return feed.Descendants("item").Select(item =>
        {
            var link = item.Element("link")?.Value ?? "";
            if (link.StartsWith('/')) link = origin + link;
            DateTimeOffset? published = DateTimeOffset.TryParse(
                item.Element("pubDate")?.Value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var at)
                ? at
                : null;
            return new BlogStoryModel(
                item.Element("title")?.Value ?? "",
                link,
                item.Element("description")?.Value ?? "",
                item.Element("category")?.Value,
                published, announced.GetValueOrDefault(link));
        }).Where(s => s.Link.Length > 0).ToArray();
    }

    public async Task<DraftModel> DraftAsync(StoryDraftInput input, CancellationToken ct)
    {
        var story = (await ListAsync(ct)).FirstOrDefault(s => s.Link == input.Link)
            ?? throw new AppException(MarketingErrors.NotFound("Story not found in the blog feed."));
        var product = await products.FindProductAsync(input.ProductId, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Product not found."));
        var read = input.Locale switch { LocaleType.Ru => "Читать", LocaleType.En => "Read", _ => "O‘qish" };
        var caption = $"{story.Title}\n\n{story.Excerpt}\n\n{read}: {story.Link}";
        var draft = await marketing.SaveDraftAsync(
            null,
            new DraftInput(DraftTitles.Cut($"Blog · {story.Title}"), product.Id, input.PresetId, input.Locale, caption,
            input.Channels, [product.HeroAssetId]), ct);
        await repository.AnnounceStoryAsync(story.Link, draft.Id, ct);
        return draft;
    }
}
