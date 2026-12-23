using OcharoMarketing.Application.Posts.Models;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Application.Posts.Queries;

/// <summary>Represents a query for one page of drafts, last updated first.</summary>
public sealed record DraftGetAllQuery : IQuery<AppResult<PageDto<DraftModel>>>
{
    /// <summary>Gets which drafts the list holds.</summary>
    public required DraftFilterModel Filter { get; init; }

    /// <summary>Gets the page.</summary>
    public required IndexedPaginationModel Page { get; init; }
}
