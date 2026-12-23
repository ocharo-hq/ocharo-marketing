using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Posts.Enums;

/// <summary>Refers to the kind of channel limit a post breaks.</summary>
public enum ChannelLimitType
{
    /// <summary>Refers to a text over the channel's length.</summary>
    [JsonStringEnumMemberName("text-length")]
    TextLength,

    /// <summary>Refers to a post without the text the channel needs.</summary>
    [JsonStringEnumMemberName("text-missing")]
    TextMissing,

    /// <summary>Refers to a post without the image the channel needs.</summary>
    [JsonStringEnumMemberName("image-missing")]
    ImageMissing,

    /// <summary>Refers to more images than the channel takes in one post.</summary>
    [JsonStringEnumMemberName("image-count")]
    ImageCount,

    /// <summary>Refers to an image in a format the channel does not take.</summary>
    [JsonStringEnumMemberName("image-format")]
    ImageFormat,

    /// <summary>Refers to an image over the channel's upload size.</summary>
    [JsonStringEnumMemberName("image-size")]
    ImageSize,
}
