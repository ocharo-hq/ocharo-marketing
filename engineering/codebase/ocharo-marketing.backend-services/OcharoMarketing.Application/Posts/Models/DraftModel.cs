using System.Text.Json.Serialization;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Posts.Enums;

namespace OcharoMarketing.Application.Posts.Models;

/// <summary>Represents a draft as the desk reads it.</summary>
public sealed record DraftModel(
    string Id,
    string Title,
    string ProductId,
    string PresetId,
    LocaleType Locale,
    string Caption,
    ChannelType[] Channels,
    string[] MediaIds,
    int Revision,
    int? ApprovedRevision,
    DraftStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    CardRecipeModel? Composition = null,
    DateTimeOffset? ArchivedAt = null)
{
    /// <summary>Gets the channel limits the post breaks; the answer to a save or a single read carries them.</summary>
    /// <remarks>Never stored: a limit is the channel's, not the draft's.</remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ChannelBreachModel>? LimitBreaches { get; init; }
}
