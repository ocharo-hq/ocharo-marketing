namespace OcharoBlog.Domain.Blog.Constants;

/// <summary>Holds the limits of a story's sections and of the sources they cite.</summary>
public static class ArticleSectionBounds
{
    /// <summary>Holds the longest allowed section heading length.</summary>
    public const int HeadingMaxLength = 200;

    /// <summary>Holds the longest allowed plain paragraph length.</summary>
    public const int ParagraphMaxLength = 4000;

    /// <summary>Holds the longest allowed list item length.</summary>
    public const int ListItemMaxLength = 600;

    /// <summary>Holds the longest allowed source label length.</summary>
    public const int SourceLabelMaxLength = 300;

    /// <summary>Holds the longest allowed length of the claim a source backs.</summary>
    public const int SourceSupportsMaxLength = 600;
}
