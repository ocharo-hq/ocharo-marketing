namespace OcharoMarketing.Domain.Core.Entities;

/// <summary>Stores a document that needs no table of its own, by its key.</summary>
public sealed class MetadataRecord
{
    /// <summary>Gets or sets the document's key.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the document.</summary>
    public string Json { get; set; } = string.Empty;
}
