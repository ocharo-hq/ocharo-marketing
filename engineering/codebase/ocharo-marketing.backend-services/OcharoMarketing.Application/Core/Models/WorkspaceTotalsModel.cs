namespace OcharoMarketing.Application.Core.Models;

/// <summary>Represents how many records Marketing holds, beyond what the workspace read lists.</summary>
public sealed record WorkspaceTotalsModel
{
    /// <summary>Gets the products, withdrawn ones included.</summary>
    public required int Products { get; init; }

    /// <summary>Gets the assets nobody archived.</summary>
    public required int Assets { get; init; }

    /// <summary>Gets the drafts nobody archived.</summary>
    public required int Drafts { get; init; }

    /// <summary>Gets the plans.</summary>
    public required int Schedules { get; init; }

    /// <summary>Gets the generation jobs.</summary>
    public required int GenerationJobs { get; init; }

    /// <summary>Gets the publication operations.</summary>
    public required int PublicationOperations { get; init; }
}
