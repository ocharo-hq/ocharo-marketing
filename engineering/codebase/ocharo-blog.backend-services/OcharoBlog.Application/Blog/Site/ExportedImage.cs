namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents one copy of a stored image an export carries.</summary>
/// <param name="Sha256">The image's SHA-256.</param>
/// <param name="Width">The copy's width, one of <see cref="Services.MediaPreview.Widths"/>.</param>
internal sealed record ExportedImage(string Sha256, int Width);
