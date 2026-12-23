using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Automation.Models;

/// <summary>Holds the posting rhythm and the draft rules; slots create plans and never queue a delivery.</summary>
public sealed record AutomationSettingsModel(
    PostingSlotModel[] Slots,
    bool DraftNewCatalogueProducts,
    string DefaultPresetId,
    ChannelType[] DefaultChannels,
    [property: JsonRequired] LocaleType DefaultLocale,
    IReadOnlyDictionary<string, string> CaptionTemplates,
    int AutoSyncHours = 0,
    int AutoFillDays = 0,
    int Revision = 0);
