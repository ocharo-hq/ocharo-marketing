using System.Text.Json.Serialization;
using OcharoMarketing.Application.Posts.Models;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>Result of filling posting slots with approved drafts.</summary>
public sealed record SlotFillReport(ScheduleModel[] Planned, string[] Skipped);
