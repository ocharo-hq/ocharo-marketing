using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Domain.Core.Constants;

/// <summary>Holds the channels each part of Marketing works with, in the order people see them.</summary>
public static class ChannelConstants
{
    /// <summary>Gets the channels a draft can target and a plan can name.</summary>
    public static IReadOnlyList<ChannelType> Posting { get; } =
        [ChannelType.Instagram, ChannelType.Telegram, ChannelType.Whatsapp, ChannelType.X];

    /// <summary>Gets the channels a recurring posting slot can fill.</summary>
    public static IReadOnlyList<ChannelType> Slot { get; } =
        [ChannelType.Instagram, ChannelType.Telegram, ChannelType.X];

    /// <summary>Gets the channels a person keeps a strategy and records engagement for.</summary>
    public static IReadOnlyList<ChannelType> Strategy { get; } =
        [
            ChannelType.Instagram,
            ChannelType.Telegram,
            ChannelType.X,
            ChannelType.Whatsapp,
            ChannelType.Blog,
            ChannelType.Atlas,
            ChannelType.Wear,
            ChannelType.Catalogue,
        ];
}
