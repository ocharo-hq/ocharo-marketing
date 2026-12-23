namespace OcharoMarketing.Application.Core.Models;

/// <summary>Names one write a person asked for once, however often its request arrives.</summary>
/// <param name="Id">The id the client made for it.</param>
/// <param name="OrganizationId">The organization the person is signed in to; the id counts within it.</param>
public sealed record WriteOperationModel(Guid Id, Guid OrganizationId);
