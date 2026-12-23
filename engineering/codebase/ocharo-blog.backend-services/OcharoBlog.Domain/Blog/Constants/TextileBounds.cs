namespace OcharoBlog.Domain.Blog.Constants;

/// <summary>Holds the limits of an Atlas object's record.</summary>
public static class TextileBounds
{
    /// <summary>Holds the longest allowed object id length.</summary>
    public const int ObjectIdMaxLength = 120;

    /// <summary>Holds the longest allowed collection name length.</summary>
    public const int CollectionMaxLength = 300;

    /// <summary>Holds the longest allowed place length.</summary>
    public const int PlaceMaxLength = 160;

    /// <summary>Holds the longest allowed period length.</summary>
    public const int PeriodMaxLength = 160;

    /// <summary>Holds the longest allowed materials length.</summary>
    public const int MaterialsMaxLength = 300;

    /// <summary>Holds the longest allowed technique length.</summary>
    public const int TechniqueMaxLength = 300;

    /// <summary>Holds the longest allowed dimensions length.</summary>
    public const int DimensionsMaxLength = 160;

    /// <summary>Holds the longest allowed maker length.</summary>
    public const int MakerMaxLength = 200;

    /// <summary>Holds the longest allowed attribution note length.</summary>
    public const int AttributionNoteMaxLength = 800;
}
