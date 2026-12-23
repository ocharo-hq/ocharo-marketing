using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>Creates a draft post announcing a blog story, using a product image as the visual.</summary>
public sealed record StoryDraftInput(
    string Link,
    string ProductId,
    ChannelType[] Channels,
    [property: JsonRequired] LocaleType Locale,
    string PresetId)
{
    /// <summary>Gets the id the client gave this request.</summary>
    [JsonRequired]
    public Guid OperationId { get; init; }
}
