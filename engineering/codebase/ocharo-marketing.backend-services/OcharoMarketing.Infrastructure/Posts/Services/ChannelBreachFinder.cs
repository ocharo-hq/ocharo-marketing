using System.Globalization;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Posts.Enums;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Core;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Infrastructure.Posts.Services;

/// <summary>Finds the channel limits a post breaks, so a person sees them before queueing it.</summary>
internal static class ChannelBreachFinder
{
    /// <summary>Lists every limit a post breaks on the named channels, in their order.</summary>
    /// <param name="caption">The post's text.</param>
    /// <param name="images">The post's images.</param>
    /// <param name="channels">The channels.</param>
    public static IReadOnlyList<ChannelBreachModel> Find(
        string caption,
        IReadOnlyList<AssetModel> images,
        IEnumerable<ChannelType> channels)
    {
        return channels
            .SelectMany(channel => FindInText(channel, caption, images.Count > 0)
                .Concat(FindInImages(channel, images)))
            .ToArray();
    }

    private static IEnumerable<ChannelBreachModel> FindInText(ChannelType channel, string caption, bool hasPhoto)
    {
        var limits = ChannelLimits.Of(channel);
        var media = ChannelMediaLimits.Of(channel);
        if (string.IsNullOrWhiteSpace(caption))
        {
            if (media.IsTextRequired)
                yield return new ChannelBreachModel
                {
                    Channel = channel,
                    Limit = ChannelLimitType.TextMissing,
                    Message = $"{NameOf(channel)} needs text with every post.",
                };
            else if (!hasPhoto && !media.IsImageRequired)
                yield return new ChannelBreachModel
                {
                    Channel = channel,
                    Limit = ChannelLimitType.TextMissing,
                    Message = $"{NameOf(channel)} needs text or an image.",
                };
            yield break;
        }

        var length = limits.Count(caption);
        var maximum = limits.MaximumFor(hasPhoto);
        if (length > maximum)
            yield return new ChannelBreachModel
            {
                Channel = channel,
                Limit = ChannelLimitType.TextLength,
                Maximum = maximum,
                Actual = length,
                Message = FormattableString.Invariant(
                    $"{NameOf(channel)} takes {maximum} characters{(hasPhoto ? " beside an image" : "")}; ")
                    + FormattableString.Invariant($"this text counts {length}."),
            };
    }

    private static IEnumerable<ChannelBreachModel> FindInImages(ChannelType channel, IReadOnlyList<AssetModel> images)
    {
        var limits = ChannelMediaLimits.Of(channel);
        if (images.Count == 0 && limits.IsImageRequired)
            yield return new ChannelBreachModel
            {
                Channel = channel,
                Limit = ChannelLimitType.ImageMissing,
                Message = $"{NameOf(channel)} needs an image with every post.",
            };
        if (images.Count > limits.MaximumImages)
            yield return new ChannelBreachModel
            {
                Channel = channel,
                Limit = ChannelLimitType.ImageCount,
                Maximum = limits.MaximumImages,
                Actual = images.Count,
                Message = limits.MaximumImages == 1
                    ? FormattableString.Invariant(
                        $"{NameOf(channel)} takes one image in a post; this one has {images.Count}.")
                    : FormattableString.Invariant(
                        $"{NameOf(channel)} takes {limits.MaximumImages} images; this post has {images.Count}."),
            };
        foreach (var image in images)
        {
            if (!ChannelMediaLimits.Takes(image.ContentType))
                yield return new ChannelBreachModel
                {
                    Channel = channel,
                    Limit = ChannelLimitType.ImageFormat,
                    AssetId = image.Id,
                    Message = $"{NameOf(channel)} takes PNG and JPEG images; {image.FileName} is another format.",
                };
            if (image.ByteLength > limits.MaximumBytes)
                yield return new ChannelBreachModel
                {
                    Channel = channel,
                    Limit = ChannelLimitType.ImageSize,
                    Maximum = limits.MaximumBytes,
                    Actual = image.ByteLength,
                    AssetId = image.Id,
                    Message = $"{NameOf(channel)} takes images up to {InMegabytes(limits.MaximumBytes.Value)} MB; "
                        + $"{image.FileName} is {InMegabytes(image.ByteLength)} MB.",
                };
        }
    }

    private static string NameOf(ChannelType channel)
    {
        return channel == ChannelType.Whatsapp ? "WhatsApp" : channel.ToString();
    }

    private static string InMegabytes(long bytes)
    {
        return (bytes / 1_048_576d).ToString("0.#", CultureInfo.InvariantCulture);
    }
}
