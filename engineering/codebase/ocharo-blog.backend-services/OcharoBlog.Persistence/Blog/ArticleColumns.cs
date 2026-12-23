namespace OcharoBlog.Persistence.Blog;

/// <summary>Holds the names of the story columns PostgreSQL computes from the story's document.</summary>
internal static class ArticleColumns
{
    /// <summary>Holds the name of the story's publication.</summary>
    public const string Publication = "Publication";

    /// <summary>Holds the name of the story's language.</summary>
    public const string Language = "Language";

    /// <summary>Holds the name of the key grouping the story's language editions.</summary>
    public const string TranslationKey = "TranslationKey";

    /// <summary>Holds the name of the SHA-256 of the story's cover.</summary>
    public const string CoverSha256 = "CoverSha256";

    /// <summary>Holds every computed column's name.</summary>
    public static readonly IReadOnlyList<string> Computed = [Publication, Language, TranslationKey, CoverSha256];
}
