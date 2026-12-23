using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>Creates one draft post per product from a caption template.</summary>
public sealed record BulkDraftInput(
    string[] ProductIds,
    [property: JsonRequired] LocaleType Locale,
    string PresetId,
    ChannelType[] Channels,
    string? Template)
{
    /// <summary>Gets the id the client gave this request.</summary>
    [JsonRequired]
    public Guid OperationId { get; init; }
}
