using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Operations.Models;

/// <summary>One immutable manual observation of a published post. Missing counts are unknown, never zero.</summary>
public sealed record EngagementInput(
    string Id,
    [property: JsonRequired] ChannelType Channel,
    string PostUrl,
    string Title,
    string? ScheduleId,
    DateTimeOffset PublishedAt, DateTimeOffset ObservedAt, long? Views, long? Reach, long? Likes, long? Comments,
    long? Shares, long? Saves, long? Clicks, long? Enquiries, long? Orders, string EvidenceNote);
