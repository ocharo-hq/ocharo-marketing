namespace OcharoBlog.Application.Blog.Enums;

/// <summary>Refers to what a catalogue read learned about the released catalogue.</summary>
public enum CatalogueReleaseStatus
{
    /// <summary>Refers to a release that was read.</summary>
    Available,

    /// <summary>Refers to a catalogue with no release, never published or withdrawn.</summary>
    NotReleased,

    /// <summary>Refers to a release that could not be read.</summary>
    Unavailable,
}
