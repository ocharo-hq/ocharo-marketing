namespace OcharoBlog.Domain.Blog.Constants;

/// <summary>Holds the limits of a story's cover text and of its image provenance.</summary>
public static class ArticleImageBounds
{
    /// <summary>Holds the longest allowed cover description length.</summary>
    public const int AltMaxLength = 400;

    /// <summary>Holds the longest allowed cover caption length.</summary>
    public const int CaptionMaxLength = 400;

    /// <summary>Holds the longest allowed card class length.</summary>
    public const int CardClassMaxLength = 40;

    /// <summary>Holds the longest allowed image credit length.</summary>
    public const int CreditMaxLength = 800;

    /// <summary>Holds the longest allowed image rights statement length.</summary>
    public const int RightsMaxLength = 800;
}
