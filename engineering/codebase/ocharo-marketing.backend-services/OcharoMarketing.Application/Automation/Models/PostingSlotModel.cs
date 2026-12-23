using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>A recurring publishing slot for one channel, in the brand's timezone (Asia/Tashkent).</summary>
public sealed record PostingSlotModel(
    string Id,
    [property: JsonRequired] ChannelType Channel,
    int[] Days,
    string Time,
    bool Enabled);
