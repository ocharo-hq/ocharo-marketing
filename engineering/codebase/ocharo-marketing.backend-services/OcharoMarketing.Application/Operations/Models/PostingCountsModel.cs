namespace OcharoMarketing.Application.Operations.Models;

/// <summary>Represents the counts the operations overview shows.</summary>
public sealed record PostingCountsModel
{
    /// <summary>Gets the approved drafts without a live plan.</summary>
    public required int ApprovedUnplanned { get; init; }

    /// <summary>Gets the deliveries waiting for their time.</summary>
    public required int Queued { get; init; }

    /// <summary>Gets the deliveries a worker holds.</summary>
    public required int Running { get; init; }

    /// <summary>Gets the deliveries a provider refused.</summary>
    public required int Failed { get; init; }

    /// <summary>Gets the deliveries whose outcome nobody can prove yet.</summary>
    public required int Unknown { get; init; }

    /// <summary>Gets the deliveries whose authorization no longer stands.</summary>
    public required int Held { get; init; }

    /// <summary>Gets the engagement observations people recorded.</summary>
    public required int Observations { get; init; }

    /// <summary>Gets the counts of each channel that has any.</summary>
    public required IReadOnlyList<ChannelCountsModel> Channels { get; init; }
}
