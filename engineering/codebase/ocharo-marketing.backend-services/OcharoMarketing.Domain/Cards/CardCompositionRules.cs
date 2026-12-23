namespace OcharoMarketing.Domain.Cards;

/// <summary>Holds the bounds a card composition keeps to, whether saved with a draft or rendered.</summary>
public static class CardCompositionRules
{
    /// <summary>The longest card title, in characters.</summary>
    public const int MaximumTitleLength = 160;

    /// <summary>The longest supporting text, in characters.</summary>
    public const int MaximumSubtitleLength = 200;

    /// <summary>The longest brand name, in characters.</summary>
    public const int MaximumBrandNameLength = 60;

    /// <summary>The smallest garment scale.</summary>
    public const double MinimumScale = 0.75;

    /// <summary>The largest garment scale.</summary>
    public const double MaximumScale = 1.05;

    /// <summary>The furthest a garment moves sideways, as a share of the card's width.</summary>
    public const double MaximumOffsetX = 0.12;

    /// <summary>The furthest a garment moves up or down, as a share of the card's height.</summary>
    public const double MaximumOffsetY = 0.06;

    /// <summary>Tells whether a card can carry this title.</summary>
    /// <param name="title">The title.</param>
    public static bool IsTitleValid(string? title) =>
        !string.IsNullOrWhiteSpace(title) && title.Length <= MaximumTitleLength;

    /// <summary>Tells whether a card can carry this supporting text, which may be empty.</summary>
    /// <param name="subtitle">The supporting text.</param>
    public static bool IsSubtitleValid(string? subtitle) => subtitle is { Length: <= MaximumSubtitleLength };

    /// <summary>Tells whether the scale and offsets keep the garment inside the card.</summary>
    /// <param name="scale">The garment scale.</param>
    /// <param name="offsetX">The sideways offset, as a share of the card's width.</param>
    /// <param name="offsetY">The vertical offset, as a share of the card's height.</param>
    public static bool IsFramingValid(double scale, double offsetX, double offsetY) =>
        scale is >= MinimumScale and <= MaximumScale
        && Math.Abs(offsetX) <= MaximumOffsetX
        && Math.Abs(offsetY) <= MaximumOffsetY;
}
