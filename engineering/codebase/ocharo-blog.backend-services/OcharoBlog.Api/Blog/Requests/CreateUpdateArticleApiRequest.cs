using OcharoBlog.Application.Blog.Commands;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Api.Blog.Requests;

/// <summary>Represents the editable body shared by article creation and update.</summary>
public sealed record CreateUpdateArticleApiRequest
{
    public int? ExpectedRevision { get; init; }
    public required string Slug { get; init; }
    public required string Topic { get; init; }
    public string Language { get; init; } = "en";
    public string Publication { get; init; } = "blog";
    public string Kind { get; init; } = "story";
    public IReadOnlyList<string>? Places { get; init; }
    public IReadOnlyList<string>? Techniques { get; init; }
    public IReadOnlyList<string>? Motifs { get; init; }
    public IReadOnlyList<string>? Occasions { get; init; }
    public IReadOnlyList<string>? TextileSlugs { get; init; }
    public TextileDetails? Textile { get; init; }
    public ImageProvenance? ImageProvenance { get; init; }
    public required string Title { get; init; }
    public string? Excerpt { get; init; }
    public string? Intro { get; init; }
    public string? Format { get; init; }
    public string? ReaderPromise { get; init; }
    public IReadOnlyList<ArticleSection>? Sections { get; init; }
    public string? Takeaway { get; init; }
    public string? ClosingQuestion { get; init; }
    public IReadOnlyList<ArticleSource>? Sources { get; init; }
    public IReadOnlyList<string>? RelatedSlugs { get; init; }
    public string? CardPrompt { get; init; }
    public ArticleCover? Cover { get; init; }
    public IReadOnlyList<string>? ProductIds { get; init; }
    public string? SeoTitle { get; init; }
    public string? SeoDescription { get; init; }
    public string? TranslationKey { get; init; }
    public string? ChangeSummary { get; init; }
}

/// <summary>Maps an article body to a create or update command.</summary>
internal static class CreateUpdateArticleApiRequestExtensions
{
    internal static ArticleCreateCommand ToCommand(this CreateUpdateArticleApiRequest request)
    {
        return new ArticleCreateCommand { Input = ToInput(request) };
    }

    internal static ArticleUpdateCommand ToCommand(this CreateUpdateArticleApiRequest request, Guid id, bool canApprove)
    {
        return new ArticleUpdateCommand { Id = id, Input = ToInput(request), CanApprove = canApprove };
    }

    private static ArticleInput ToInput(CreateUpdateArticleApiRequest request)
    {
        return new ArticleInput
        {
            ExpectedRevision = request.ExpectedRevision,
            Slug = request.Slug,
            Topic = request.Topic,
            Language = request.Language,
            Publication = request.Publication,
            Kind = request.Kind,
            Places = request.Places ?? [],
            Techniques = request.Techniques ?? [],
            Motifs = request.Motifs ?? [],
            Occasions = request.Occasions ?? [],
            TextileSlugs = request.TextileSlugs ?? [],
            Textile = request.Textile,
            ImageProvenance = request.ImageProvenance,
            Title = request.Title,
            Excerpt = request.Excerpt,
            Intro = request.Intro,
            Format = request.Format,
            ReaderPromise = request.ReaderPromise,
            Sections = request.Sections ?? [],
            Takeaway = request.Takeaway,
            ClosingQuestion = request.ClosingQuestion,
            Sources = request.Sources ?? [],
            RelatedSlugs = request.RelatedSlugs ?? [],
            CardPrompt = request.CardPrompt,
            Cover = request.Cover,
            ProductIds = request.ProductIds ?? [],
            SeoTitle = request.SeoTitle,
            SeoDescription = request.SeoDescription,
            TranslationKey = request.TranslationKey,
            ChangeSummary = request.ChangeSummary,
        };
    }
}
