using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Application.Blog.Models;

/// <summary>Represents a topic with its revision stamp.</summary>
/// <param name="Key">The topic's key.</param>
/// <param name="Name">The topic's English name.</param>
/// <param name="Short">The topic's English navigation label.</param>
/// <param name="Description">The topic's English description.</param>
/// <param name="SortOrder">The topic's place in the navigation.</param>
/// <param name="Translations">The topic's labels in other languages; none when it has English ones only.</param>
/// <param name="Revision">The revision the topic was read at; a save sends it back.</param>
public sealed record TopicModel(
    string Key,
    string Name,
    string Short,
    string Description,
    int SortOrder,
    IReadOnlyDictionary<string, TopicText>? Translations,
    int Revision);
