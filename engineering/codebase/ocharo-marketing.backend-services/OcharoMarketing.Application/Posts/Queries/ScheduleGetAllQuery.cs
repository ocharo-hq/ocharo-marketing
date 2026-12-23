using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Application.Posts.Queries;

/// <summary>Represents a query for one page of plans, latest first.</summary>
public sealed record ScheduleGetAllQuery : IQuery<AppResult<PageDto<ScheduleModel>>>
{
    /// <summary>Gets which plans the list holds.</summary>
    public required ScheduleFilterModel Filter { get; init; }

    /// <summary>Gets the page.</summary>
    public required IndexedPaginationModel Page { get; init; }
}
