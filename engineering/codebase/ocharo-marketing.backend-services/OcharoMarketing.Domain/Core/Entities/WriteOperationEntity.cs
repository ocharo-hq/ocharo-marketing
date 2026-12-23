using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Domain.Core.Entities;

/// <summary>Represents one write a client named, so a repeat after a lost answer gets the first result.</summary>
public sealed class WriteOperationEntity
{
    /// <summary>Gets or sets the organization the client writes for; an id counts within it.</summary>
    public Guid OrganizationId { get; set; }

    /// <summary>Gets or sets the id the client gave the write.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets what the write does.</summary>
    public WriteOperationType Type { get; set; }

    /// <summary>Gets or sets the SHA-256 of what was asked, which a repeat must match.</summary>
    public string Fingerprint { get; set; } = string.Empty;

    /// <summary>Gets or sets how far the write has come.</summary>
    public WriteOperationStatus Status { get; set; }

    /// <summary>Gets or sets the ids of what the write made, or the paid text; null until it completed.</summary>
    public string? ResultJson { get; set; }

    /// <summary>Gets or sets when the first request came.</summary>
    public DateTimeOffset StartedAt { get; set; }
}
