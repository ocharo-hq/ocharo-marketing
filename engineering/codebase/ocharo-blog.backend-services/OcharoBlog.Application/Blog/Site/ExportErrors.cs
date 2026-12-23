using OcharoBlog.Application.Blog.Errors;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Holds the refusals of a static export that would come out incomplete.</summary>
internal static class ExportErrors
{
    /// <summary>Creates the error for an export whose pieces cannot be read from the catalogue.</summary>
    /// <returns>The refusal, answered as unavailable.</returns>
    public static AppError CatalogueUnavailable()
    {
        return BlogErrors.Unavailable("The catalogue cannot be read now, so nothing was exported. Try again shortly.");
    }

    /// <summary>Creates the error for an export of an edition whose released file cannot be downloaded.</summary>
    /// <returns>The refusal, answered as the invalid input the API has always called it.</returns>
    public static AppError EditionFileMissing()
    {
        return BlogErrors.Invalid("The released catalogue file is unavailable. Retry after Platform is reachable.");
    }

    /// <summary>Creates the error for an export that shows a stored image no store can read.</summary>
    /// <param name="sha256">The SHA-256 of the missing image.</param>
    /// <returns>The refusal, answered as unavailable.</returns>
    public static AppError ImageMissing(string sha256)
    {
        return BlogErrors.Unavailable($"Image {sha256} cannot be read, so nothing was exported.");
    }

    /// <summary>Creates the error for an export that shows a piece whose photograph cannot be downloaded.</summary>
    /// <param name="productId">The identifier of the piece.</param>
    /// <returns>The refusal, answered as unavailable.</returns>
    public static AppError PieceImageMissing(string productId)
    {
        return BlogErrors.Unavailable($"The image of piece {productId} cannot be read, so nothing was exported.");
    }
}
