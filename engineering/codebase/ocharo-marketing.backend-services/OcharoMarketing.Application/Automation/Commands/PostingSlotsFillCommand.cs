using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Core.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Automation.Commands;

/// <summary>Represents a command that fills the posting slots ahead with approved drafts.</summary>
public sealed record PostingSlotsFillCommand : ICommand<AppResult<SlotFillReport>>
{
    /// <summary>Gets how many days ahead to plan.</summary>
    public required int Days { get; init; }

    /// <summary>Gets the name the client gave this write; a repeat gets the first result.</summary>
    public required WriteOperationModel WriteOperation { get; init; }
}
