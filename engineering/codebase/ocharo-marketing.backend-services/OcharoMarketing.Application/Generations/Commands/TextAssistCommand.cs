using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Domain.Core.Enums;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Generations.Commands;

/// <summary>Represents a command that asks the text provider to assist with copy.</summary>
public sealed record TextAssistCommand : ICommand<AppResult<TextAssistanceModel>>
{
    /// <summary>Gets the operator's prompt.</summary>
    public required string Prompt { get; init; }

    /// <summary>Gets the assistance asked for.</summary>
    public required string Operation { get; init; }

    /// <summary>Gets the copy's language.</summary>
    public required LocaleType Locale { get; init; }

    /// <summary>Gets the name the client gave this write; a repeat gets the first result.</summary>
    public required WriteOperationModel WriteOperation { get; init; }
}
