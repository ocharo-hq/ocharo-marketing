using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Operations.Models;

/// <summary>Operator-owned strategy; an inactive empty default makes no business commitment.</summary>
public sealed record ChannelStrategyModel(
    [property: JsonRequired] ChannelType Channel,
    int Revision,
    bool Active,
    string Audience,
    string Purpose,
    string Formats,
    string Pillars,
    string Owner,
    string ProfileUrl,
    int WeeklyTarget,
    int ReviewEveryDays,
    DateTimeOffset? UpdatedAt);
