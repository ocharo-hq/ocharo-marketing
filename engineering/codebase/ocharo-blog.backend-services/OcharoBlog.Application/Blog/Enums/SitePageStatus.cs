namespace OcharoBlog.Application.Blog.Enums;

/// <summary>Refers to how a public page answers its path.</summary>
public enum SitePageStatus
{
    /// <summary>Refers to the content the path names.</summary>
    Found,

    /// <summary>Refers to a path no content answers.</summary>
    NotFound,

    /// <summary>Refers to content that cannot be read now and may return.</summary>
    Unavailable,

    /// <summary>Refers to content that has another address now.</summary>
    Moved,
}
