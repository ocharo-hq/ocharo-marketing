namespace OcharoMarketing.Application.Deliveries.Models;

/// <summary>Carries what a queue action names: the revisions and the connection it was confirmed on.</summary>
public sealed record QueuePublicationInput(
    int ExpectedDraftRevision,
    string ConnectionId,
    int ExpectedConnectionRevision,
    string OperationId);
