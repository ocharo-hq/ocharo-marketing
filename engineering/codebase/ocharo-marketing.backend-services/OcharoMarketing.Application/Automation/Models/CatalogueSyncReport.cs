using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>What a catalogue sync did.</summary>
public sealed record CatalogueSyncReport(
    int Received,
    int Created,
    int Updated,
    int ImagesStored,
    string[] NewProductIds,
    string[] DraftIds,
    string[] Warnings)
{
    /// <summary>Gets the products the catalogue stopped listing.</summary>
    public string[] WithdrawnProductIds { get; init; } = [];
}
