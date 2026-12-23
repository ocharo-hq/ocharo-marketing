using OcharoBlog.Application.Blog.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Application.Blog.Queries;

/// <summary>Represents a query to get every topic in reading order.</summary>
public sealed record TopicGetAllQuery : IQuery<AppResult<IReadOnlyList<TopicModel>>>;
