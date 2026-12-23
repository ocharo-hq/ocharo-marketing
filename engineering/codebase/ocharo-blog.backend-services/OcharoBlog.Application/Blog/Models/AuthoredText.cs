namespace OcharoBlog.Application.Blog.Models;

/// <summary>Represents one text an editor sent.</summary>
/// <param name="Name">What the editor calls the field, as a refusal names it: <c>heading of section 2</c>.</param>
/// <param name="Value">The text; none when the editor left it out.</param>
public sealed record AuthoredText(string Name, string? Value);
