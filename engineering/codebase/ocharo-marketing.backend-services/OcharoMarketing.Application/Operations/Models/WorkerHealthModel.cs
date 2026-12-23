using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Operations.Models;

/// <summary>Reports this host's real background worker lifecycle; restarted hosts begin unobserved.</summary>
public sealed record WorkerHealthModel(
    string Worker,
    string Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CheckedAt,
    DateTimeOffset? LastSuccessAt, string? LastError, int PollSeconds);
