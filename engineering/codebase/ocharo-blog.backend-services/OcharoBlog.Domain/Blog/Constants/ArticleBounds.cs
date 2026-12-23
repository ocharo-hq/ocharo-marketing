namespace OcharoBlog.Domain.Blog.Constants;

/// <summary>Holds the limits of a story's own text and lists.</summary>
public static class ArticleBounds
{
    /// <summary>Holds the longest allowed title length.</summary>
    public const int TitleMaxLength = 200;

    /// <summary>Holds the longest allowed excerpt length.</summary>
    public const int ExcerptMaxLength = 400;

    /// <summary>Holds the longest allowed introduction length.</summary>
    public const int IntroMaxLength = 4000;

    /// <summary>Holds the longest allowed editorial format label length.</summary>
    public const int FormatMaxLength = 80;

    /// <summary>Holds the longest allowed reader promise length.</summary>
    public const int ReaderPromiseMaxLength = 400;

    /// <summary>Holds the longest allowed takeaway length.</summary>
    public const int TakeawayMaxLength = 600;

    /// <summary>Holds the longest allowed closing question length.</summary>
    public const int ClosingQuestionMaxLength = 400;

    /// <summary>Holds the longest allowed card prompt length.</summary>
    public const int CardPromptMaxLength = 120;

    /// <summary>Holds the longest allowed search title length.</summary>
    public const int SeoTitleMaxLength = 120;

    /// <summary>Holds the longest allowed search description length.</summary>
    public const int SeoDescriptionMaxLength = 300;

    /// <summary>Holds the length a revision's summary is cut to.</summary>
    public const int ChangeSummaryMaxLength = 200;

    /// <summary>Holds the longest allowed tag length.</summary>
    public const int TagMaxLength = 80;

    /// <summary>Holds the most tags one axis of a story takes.</summary>
    public const int TagMaxCount = 12;

    /// <summary>Holds the most related stories a story names.</summary>
    public const int RelatedMaxCount = 3;

    /// <summary>Holds the most Atlas objects a story links.</summary>
    public const int TextileLinkMaxCount = 12;

    /// <summary>Holds the most catalogue pieces a story shows.</summary>
    public const int ProductMaxCount = 6;

    /// <summary>Holds the longest allowed catalogue piece id length.</summary>
    public const int ProductIdMaxLength = 64;
}
