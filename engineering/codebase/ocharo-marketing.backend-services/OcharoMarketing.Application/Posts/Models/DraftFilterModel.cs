using OcharoMarketing.Domain.Posts.Enums;

namespace OcharoMarketing.Application.Posts.Models;

/// <summary>Represents which drafts a list holds.</summary>
public sealed record DraftFilterModel
{
    /// <summary>Gets the review status; none keeps both.</summary>
    public DraftStatus? Status { get; init; }

    /// <summary>Gets a value indicating whether the list holds the archived drafts instead of the others.</summary>
    public bool IsArchived { get; init; }

    /// <summary>Gets the text the title holds, in any letter case; none keeps every title.</summary>
    public string? SearchText { get; init; }
}
