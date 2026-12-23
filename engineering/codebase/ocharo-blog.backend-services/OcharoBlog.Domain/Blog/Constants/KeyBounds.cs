namespace OcharoBlog.Domain.Blog.Constants;

/// <summary>Holds the lengths of the keys the blog store holds.</summary>
/// <remarks>Change a value together with the store's check of the same key, in a new migration.</remarks>
public static class KeyBounds
{
    /// <summary>Holds the longest allowed story address length.</summary>
    public const int SlugMaxLength = 90;

    /// <summary>Holds the longest allowed translation key length; a key starts as a story's address.</summary>
    public const int TranslationKeyMaxLength = SlugMaxLength;

    /// <summary>Holds the longest allowed topic key length.</summary>
    public const int TopicKeyMaxLength = 40;

    /// <summary>Holds the length of a stored image's lowercase hex SHA-256.</summary>
    public const int Sha256Length = 64;

    /// <summary>Holds the longest allowed stored image name length.</summary>
    public const int FileNameMaxLength = 150;
}
