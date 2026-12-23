using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Posts.Models;

/// <summary>Carries what a plan names: the draft's revision, the channel and the time.</summary>
public sealed record ScheduleInput(
    int ExpectedRevision,
    [property: JsonRequired] ChannelType Channel,
    DateTimeOffset ScheduledAt);
