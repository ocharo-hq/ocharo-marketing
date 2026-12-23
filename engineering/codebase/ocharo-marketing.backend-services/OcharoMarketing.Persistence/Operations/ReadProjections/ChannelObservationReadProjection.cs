namespace OcharoMarketing.Persistence.Operations.ReadProjections;

/// <summary>Represents what people and providers observed on one channel.</summary>
internal sealed record ChannelObservationReadProjection
{
    /// <summary>Gets the channel.</summary>
    public required string Channel { get; init; }

    /// <summary>Gets the posts of the week people recorded, beside the confirmed ones.</summary>
    public required int ManualPosts { get; init; }

    /// <summary>Gets the posts of the week the provider confirmed.</summary>
    public required int ConfirmedReceipts { get; init; }

    /// <summary>Gets when engagement was last observed.</summary>
    public DateTimeOffset? LastObservedAt { get; init; }
}
