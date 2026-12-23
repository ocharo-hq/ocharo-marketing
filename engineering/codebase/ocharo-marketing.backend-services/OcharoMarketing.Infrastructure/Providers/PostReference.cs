namespace OcharoMarketing.Infrastructure.Providers;

/// <summary>Represents one post of a channel, as an operator names it.</summary>
/// <param name="Id">The provider's post id.</param>
/// <param name="Url">The post's address; none when the operator gave the id alone.</param>
internal sealed record PostReference(string Id, string? Url);
