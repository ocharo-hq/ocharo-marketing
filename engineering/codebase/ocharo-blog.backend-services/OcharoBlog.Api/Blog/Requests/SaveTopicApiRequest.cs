using System.Text.Json.Serialization;
using OcharoBlog.Application.Blog.Commands;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Api.Blog.Requests;

/// <summary>Represents the editable body of a topic; its route names the key.</summary>
public sealed record SaveTopicApiRequest
{
    /// <summary>Gets the revision the editor read; 0 creates the topic.</summary>
    public int? ExpectedRevision { get; init; }

    /// <summary>Gets the English name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the English navigation label.</summary>
    public string? Short { get; init; }

    /// <summary>Gets the English description.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the place in the navigation; none when the editor's field holds no whole number.</summary>
    [JsonConverter(typeof(WholeNumberJsonConverter))]
    public int? SortOrder { get; init; }

    /// <summary>Gets the labels in other languages, by language.</summary>
    public IReadOnlyDictionary<string, TopicText>? Translations { get; init; }
}

/// <summary>Maps a topic body to its save command.</summary>
internal static class SaveTopicApiRequestExtensions
{
    internal static TopicSaveCommand ToCommand(this SaveTopicApiRequest request, string key)
    {
        return new TopicSaveCommand
        {
            Key = key,
            Name = request.Name,
            Short = request.Short,
            Description = request.Description,
            SortOrder = request.SortOrder,
            Translations = request.Translations,
            ExpectedRevision = request.ExpectedRevision,
        };
    }
}
