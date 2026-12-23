namespace OcharoMarketing.Application.Products.Models;

/// <summary>Holds a product's copy in one language, from the catalogue; a draft until the owner approves it.</summary>
public sealed record ProductCopyModel(
    string Status,
    string? Name,
    string? Fabric,
    string? Decoration,
    string? Description);
