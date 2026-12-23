using System.Text.Json.Serialization;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Posts.Models;

/// <summary>Carries the fields a member writes on a draft.</summary>
public sealed record DraftInput(
    string Title,
    string ProductId,
    string PresetId,
    [property: JsonRequired] LocaleType Locale,
    string Caption,
    ChannelType[] Channels,
    string[]? MediaIds = null,
    int? ExpectedRevision = null,
    CardRecipeModel? Composition = null)
{
    /// <summary>Gets the id the client gave a new draft; a revision needs none.</summary>
    public Guid? OperationId { get; init; }
}
