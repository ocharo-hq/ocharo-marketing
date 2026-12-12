using OcharoBlog.Domain.Blog;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Application.Blog.Commands;

/// <summary>Represents a command to create or replace a topic.</summary>
public sealed record TopicSaveCommand : ICommand<AppResult<TopicDocument>>
{
    /// <summary>Gets the topic, keyed as its route names it.</summary>
    public required TopicDocument Topic { get; init; }
}
