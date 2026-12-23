using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Carries what a queue action was confirmed on: the revisions, the connection and the time.</summary>
public sealed record QueuePublicationInput(
    int ExpectedDraftRevision,
    string ConnectionId,
    int ExpectedConnectionRevision,
    string OperationId,
    [property: JsonRequired] DateTimeOffset ExpectedScheduledAt);
