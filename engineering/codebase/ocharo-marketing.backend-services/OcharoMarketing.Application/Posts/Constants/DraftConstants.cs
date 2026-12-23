namespace OcharoMarketing.Application.Posts.Constants;

/// <summary>Holds the limits a draft is bound by, whatever its channels take.</summary>
public static class DraftConstants
{
    /// <summary>The longest title, in characters.</summary>
    public const int MaximumTitleLength = 160;

    /// <summary>The longest caption, in characters.</summary>
    public const int MaximumCaptionLength = 10_000;

    /// <summary>The most images.</summary>
    public const int MaximumImages = 10;
}
