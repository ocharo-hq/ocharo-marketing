namespace OcharoMarketing.Persistence.Import;

/// <summary>How a copied column is held on each side, which fixes the canonical value both sides hash to.</summary>
public enum ImportColumnType
{
    /// <summary>SQLite <c>TEXT</c> to <c>text</c>; the string itself.</summary>
    Text,

    /// <summary>SQLite <c>TEXT</c> with JSON to <c>jsonb</c>, compared with sorted keys and plain numbers.</summary>
    Document,

    /// <summary>SQLite <c>INTEGER</c> to <c>integer</c>; the number.</summary>
    Integer,

    /// <summary>SQLite <c>INTEGER</c> Unix milliseconds to <c>timestamptz</c>, compared in microseconds.</summary>
    UnixMilliseconds,

    /// <summary>SQLite <c>TEXT</c> with a <c>DateTimeOffset</c> to <c>timestamptz</c>, in microseconds.</summary>
    OffsetText,

    /// <summary>SQLite <c>TEXT</c> with an Identity id to a <c>uuid</c>; any other text counts as unresolved.</summary>
    IdentityId,

    /// <summary>SQLite <c>INTEGER</c> 0 or 1 to <c>boolean</c>, compared as the number.</summary>
    Boolean,
}
