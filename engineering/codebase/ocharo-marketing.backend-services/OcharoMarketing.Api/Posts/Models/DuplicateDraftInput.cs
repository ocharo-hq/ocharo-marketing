namespace OcharoMarketing.Api.Posts.Models;

/// <summary>Represents the body of a post's copy.</summary>
public sealed record DuplicateDraftInput
{
    /// <summary>Gets the id the client gave this request.</summary>
    public required Guid OperationId { get; init; }
}
