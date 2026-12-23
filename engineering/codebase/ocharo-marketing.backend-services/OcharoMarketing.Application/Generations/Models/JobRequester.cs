namespace OcharoMarketing.Application.Generations.Models;

/// <summary>Records who asked for a job: the work runs as the service and keeps their ids, never a token.</summary>
public sealed record JobRequester(string Subject, string OrganizationId);
