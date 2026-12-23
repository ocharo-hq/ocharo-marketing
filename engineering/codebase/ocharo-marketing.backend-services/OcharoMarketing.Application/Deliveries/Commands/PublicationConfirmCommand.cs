using OcharoMarketing.Application.Deliveries.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Deliveries.Commands;

/// <summary>Represents a command that settles an unknown delivery by an operator's word.</summary>
public sealed record PublicationConfirmCommand : ICommand<AppResult<PublicationOperationModel>>
{
    /// <summary>Gets the plan.</summary>
    public required string ScheduleId { get; init; }

    /// <summary>Gets what the operator found.</summary>
    public required ConfirmPublicationInput Input { get; init; }

    /// <summary>Gets the signed-in operator; none refuses the confirmation.</summary>
    public string? ConfirmedBy { get; init; }
}
