using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Domain.Core;

/// <summary>Holds the longest text a posting channel takes, and counts a text the way that channel does.</summary>
public sealed partial class ChannelLimits
{
    /// <summary>What a link weighs on X, whatever its length.</summary>
    private const int XLinkWeight = 23;

    /// <summary>What an emoji, and a character outside the light ranges, weighs on X.</summary>
    private const int XHeavyWeight = 2;

    private static readonly ChannelLimits Instagram = new(ChannelType.Instagram, 2200, 2200, text => text.Length);
    private static readonly ChannelLimits Telegram = new(ChannelType.Telegram, 4096, 1024, text => text.Length);
    private static readonly ChannelLimits Whatsapp = new(ChannelType.Whatsapp, 4096, 1024, text => text.Length);
    private static readonly ChannelLimits X = new(ChannelType.X, 280, 280, WeighForX);

    private readonly Func<string, int> _count;

    private ChannelLimits(ChannelType channel, int maximumText, int maximumCaption, Func<string, int> count)
    {
        Channel = channel;
        MaximumText = maximumText;
        MaximumCaption = maximumCaption;
        _count = count;
    }

    /// <summary>Gets the channel.</summary>
    public ChannelType Channel { get; }

    /// <summary>Gets the longest text of a post without a photo, in the channel's own count.</summary>
    public int MaximumText { get; }

    /// <summary>Gets the longest text beside a photo, in the channel's own count.</summary>
    public int MaximumCaption { get; }

    /// <summary>Returns a posting channel's limits.</summary>
    /// <param name="channel">The channel.</param>
    /// <exception cref="ArgumentOutOfRangeException">The channel takes no posts.</exception>
    public static ChannelLimits Of(ChannelType channel) => channel switch
    {
        ChannelType.Instagram => Instagram,
        ChannelType.Telegram => Telegram,
        ChannelType.Whatsapp => Whatsapp,
        ChannelType.X => X,
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "This channel takes no posts."),
    };

    /// <summary>Returns the longest text the channel takes.</summary>
    /// <param name="hasPhoto">Whether the post carries a photo.</param>
    public int MaximumFor(bool hasPhoto) => hasPhoto ? MaximumCaption : MaximumText;

    /// <summary>Counts a text as the channel does.</summary>
    /// <param name="text">The post's text.</param>
    public int Count(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _count(text);
    }

    /// <summary>Tells whether the channel takes a text at its full length.</summary>
    /// <param name="text">The post's text.</param>
    /// <param name="hasPhoto">Whether the post carries a photo.</param>
    public bool Fits(string text, bool hasPhoto) => Count(text) <= MaximumFor(hasPhoto);

    private static int WeighForX(string text)
    {
        var composed = text.Normalize(NormalizationForm.FormC);
        var weight = 0;
        var position = 0;
        foreach (var link in XLink().EnumerateMatches(composed))
        {
            weight += WeighProseForX(composed[position..link.Index]) + XLinkWeight;
            position = link.Index + link.Length;
        }
        return weight + WeighProseForX(composed[position..]);
    }

    private static int WeighProseForX(string prose)
    {
        var weight = 0;
        var characters = StringInfo.GetTextElementEnumerator(prose);
        while (characters.MoveNext())
        {
            var character = characters.GetTextElement();
            weight += character.EnumerateRunes().Any(IsEmojiPart)
                ? XHeavyWeight
                : character.EnumerateRunes().Sum(rune => IsLightOnX(rune.Value) ? 1 : XHeavyWeight);
        }
        return weight;
    }

    /// <summary>Tells whether a code point makes its whole character an emoji.</summary>
    private static bool IsEmojiPart(Rune rune) => rune.Value is 0xFE0F or 0x20E3 or >= 0x1F000 and <= 0x1FAFF;

    /// <summary>Tells whether X counts a code point once: Latin, Cyrillic and common punctuation.</summary>
    private static bool IsLightOnX(int value) =>
        value is <= 4351 or >= 8192 and <= 8205 or >= 8208 and <= 8223 or >= 8242 and <= 8247;

    // A link starts with its scheme, or is a bare host with a lowercase ending; a closing full stop stays outside it.
    [GeneratedRegex(
        @"(?:(?<![A-Za-z0-9@$#])(?i:https?://(?:[\p{L}\p{N}](?:[\p{L}\p{N}\-]*[\p{L}\p{N}])?\.)+\p{L}{2,})"
            + @"|(?<![A-Za-z0-9_@$#./\-])(?:[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?\.)+[a-z]{2,})"
            + @"(?![A-Za-z0-9@\-])(?::\d+)?(?:[/?](?:\S*[\w/=&#%+\-~@$])?)?",
        RegexOptions.CultureInvariant)]
    private static partial Regex XLink();
}
