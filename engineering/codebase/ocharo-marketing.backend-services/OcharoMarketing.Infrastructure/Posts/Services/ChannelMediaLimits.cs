using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Infrastructure.Posts.Services;

/// <summary>Holds what one post on a channel must carry, and the images it takes.</summary>
internal sealed record ChannelMediaLimits
{
    /// <summary>The image types every posting channel takes.</summary>
    private static readonly string[] ContentTypes = ["image/png", "image/jpeg"];

    /// <summary>Gets the most images.</summary>
    public required int MaximumImages { get; init; }

    /// <summary>Gets the largest image, in bytes; none where the channel names no size.</summary>
    public long? MaximumBytes { get; init; }

    /// <summary>Gets a value indicating whether a post needs text.</summary>
    public bool IsTextRequired { get; init; }

    /// <summary>Gets a value indicating whether a post needs an image.</summary>
    public bool IsImageRequired { get; init; }

    /// <summary>Returns a posting channel's limits.</summary>
    /// <param name="channel">The channel.</param>
    public static ChannelMediaLimits Of(ChannelType channel)
    {
        return channel switch
        {
            ChannelType.Instagram => new ChannelMediaLimits { MaximumImages = 10, IsImageRequired = true },
            ChannelType.Telegram => new ChannelMediaLimits
            {
                MaximumImages = 1,
                MaximumBytes = 10 * 1024 * 1024,
                IsTextRequired = true,
            },
            ChannelType.Whatsapp => new ChannelMediaLimits { MaximumImages = 1, MaximumBytes = 5 * 1024 * 1024 },
            ChannelType.X => new ChannelMediaLimits
            {
                MaximumImages = 1,
                MaximumBytes = 5 * 1024 * 1024,
                IsTextRequired = true,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "This channel takes no posts."),
        };
    }

    /// <summary>Tells whether the channels take an image of a media type.</summary>
    public static bool Takes(string contentType) => ContentTypes.Contains(contentType, StringComparer.Ordinal);
}
