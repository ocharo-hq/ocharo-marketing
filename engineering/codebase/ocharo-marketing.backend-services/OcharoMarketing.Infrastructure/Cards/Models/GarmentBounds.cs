namespace OcharoMarketing.Infrastructure.Cards.Models;

/// <summary>Represents where the visible garment sits inside its image, in pixels.</summary>
/// <param name="ImageWidth">The image's width.</param>
/// <param name="ImageHeight">The image's height.</param>
/// <param name="Left">The garment's first column.</param>
/// <param name="Top">The garment's first row.</param>
/// <param name="Right">The garment's last column.</param>
/// <param name="Bottom">The garment's last row.</param>
internal sealed record GarmentBounds(int ImageWidth, int ImageHeight, int Left, int Top, int Right, int Bottom);
