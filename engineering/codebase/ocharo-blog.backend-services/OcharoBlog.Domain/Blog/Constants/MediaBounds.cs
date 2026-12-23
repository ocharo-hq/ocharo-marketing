namespace OcharoBlog.Domain.Blog.Constants;

/// <summary>Holds the limits of an image Editorial stores, edits or receives.</summary>
public static class MediaBounds
{
    /// <summary>Holds the largest image in MiB, as refusals name it.</summary>
    public const int MaxMebibytes = 20;

    /// <summary>Holds the largest image in bytes.</summary>
    public const int MaxBytes = MaxMebibytes * 1024 * 1024;

    /// <summary>Holds the largest upload request: the image and 1 MiB for the form around it.</summary>
    public const int UploadRequestMaxBytes = MaxBytes + 1024 * 1024;

    /// <summary>Holds the most pixels an image has when it is opened or made.</summary>
    public const long MaxPixels = 20_000_000;

    /// <summary>Holds the longest side of an image an edit makes, in pixels.</summary>
    public const int MaxDimension = 8192;
}
