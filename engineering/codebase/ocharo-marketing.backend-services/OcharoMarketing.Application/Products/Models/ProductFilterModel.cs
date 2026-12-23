namespace OcharoMarketing.Application.Products.Models;

/// <summary>Represents which products a list holds.</summary>
public sealed record ProductFilterModel
{
    /// <summary>Gets whether to keep only withdrawn products, or only listed ones; none keeps both.</summary>
    public bool? IsWithdrawn { get; init; }

    /// <summary>Gets the text the id or name holds, in any letter case; none keeps every product.</summary>
    public string? SearchText { get; init; }
}
