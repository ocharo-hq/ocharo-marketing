namespace OcharoMarketing.Persistence.Operations.ReadProjections;

/// <summary>Represents one saved metric document of a plan.</summary>
internal sealed record MetricReadProjection
{
    /// <summary>Gets the plan.</summary>
    public required string ScheduleId { get; init; }

    /// <summary>Gets the document.</summary>
    public required string Json { get; init; }

    /// <summary>Gets how many documents of the plan exist.</summary>
    public required int Total { get; init; }
}
