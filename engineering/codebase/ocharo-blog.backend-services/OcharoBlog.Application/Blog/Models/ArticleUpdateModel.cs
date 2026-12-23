using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Application.Blog.Models;

/// <summary>Represents a story's next revision and the revision it replaces.</summary>
/// <param name="Record">The story as the next revision holds it.</param>
/// <param name="ExpectedRevision">The revision the change was made on.</param>
/// <param name="Summary">What changed, as the history shows it.</param>
public sealed record ArticleUpdateModel(ArticleRecord Record, int ExpectedRevision, string Summary);
