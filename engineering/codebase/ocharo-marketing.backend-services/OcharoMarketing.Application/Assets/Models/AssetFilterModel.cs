namespace OcharoMarketing.Application.Assets.Models;

/// <summary>Represents which assets a list holds.</summary>
public sealed record AssetFilterModel
{
    /// <summary>Gets the role, such as <c>fabric</c>; none keeps all.</summary>
    public string? Role { get; init; }

    /// <summary>Gets a value indicating whether the list holds the archived assets instead of the others.</summary>
    public bool IsArchived { get; init; }

    /// <summary>Gets the text the file name, source note or role holds, in any letter case; none keeps all.</summary>
    public string? SearchText { get; init; }
}
