using OcharoBlog.Application.Blog.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Application.Blog.Queries;

/// <summary>Represents a query to get whether background removal is available.</summary>
public sealed record MediaBackgroundRemovalStatusGetQuery : IQuery<AppResult<ImageWorkerStatus>>;
