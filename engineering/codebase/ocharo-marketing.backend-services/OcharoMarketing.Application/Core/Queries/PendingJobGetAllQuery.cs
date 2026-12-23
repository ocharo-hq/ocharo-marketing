using OcharoMarketing.Application.Core.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.Core.Queries;

/// <summary>Represents a query for every generation job that has not finished, oldest first.</summary>
public sealed record PendingJobGetAllQuery : IQuery<AppResult<IReadOnlyList<PendingJobModel>>>;
