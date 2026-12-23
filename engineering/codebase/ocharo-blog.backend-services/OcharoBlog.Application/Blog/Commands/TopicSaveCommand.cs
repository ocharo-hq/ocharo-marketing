using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Domain.Blog;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Application.Blog.Commands;

/// <summary>Represents a command to create or replace a topic.</summary>
public sealed record TopicSaveCommand : ICommand<AppResult<TopicModel>>
{
    /// <summary>Gets the key its route names.</summary>
    public required string Key { get; init; }

    /// <summary>Gets the English name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the English navigation label.</summary>
    public string? Short { get; init; }

    /// <summary>Gets the English description.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the place in the navigation; none when the request sent no whole number.</summary>
    public int? SortOrder { get; init; }

    /// <summary>Gets the labels in other languages, by language.</summary>
    public IReadOnlyDictionary<string, TopicText>? Translations { get; init; }

    /// <summary>Gets the revision the editor read: 0 for a new topic, none when the request sent none.</summary>
    public int? ExpectedRevision { get; init; }
}
