using OcharoMarketing.Application.Cards.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Cards.Queries;

/// <summary>Represents a query for whether this host can render cards.</summary>
public sealed record CardRendererStatusGetQuery : IQuery<AppResult<CardRendererStatusModel>>
{
}
