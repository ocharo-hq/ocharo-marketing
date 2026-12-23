using OcharoMarketing.Application.Posts.Enums;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Posts.Models;

/// <summary>Represents one channel limit a post breaks.</summary>
public sealed record ChannelBreachModel
{
    /// <summary>Gets the channel.</summary>
    public required ChannelType Channel { get; init; }

    /// <summary>Gets the kind of limit.</summary>
    public required ChannelLimitType Limit { get; init; }

    /// <summary>Gets the most the channel takes, in its own count; none for a limit that is no number.</summary>
    public long? Maximum { get; init; }

    /// <summary>Gets what the post holds, in the channel's own count; none for a limit that is no number.</summary>
    public long? Actual { get; init; }

    /// <summary>Gets the image that breaks the limit; none for a limit of the whole post.</summary>
    public string? AssetId { get; init; }

    /// <summary>Gets the explanation a person reads.</summary>
    public required string Message { get; init; }
}
