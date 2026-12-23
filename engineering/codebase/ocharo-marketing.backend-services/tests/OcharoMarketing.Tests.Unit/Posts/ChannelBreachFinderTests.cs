using AwesomeAssertions;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Posts.Enums;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Infrastructure.Posts.Services;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Posts;

/// <summary>Every limit a post breaks, named before anyone queues it.</summary>
public sealed class ChannelBreachFinderTests
{
    private static readonly ChannelType[] All =
        [ChannelType.Instagram, ChannelType.Telegram, ChannelType.Whatsapp, ChannelType.X];

    [Fact]
    public void Find_ShouldReturnNothing_WhenEveryChannelTakesThePost()
    {
        ChannelBreachFinder.Find("Nimcha", [Image("front")], All).Should().BeEmpty();
    }

    [Fact]
    public void Find_ShouldCountAsTheChannelDoes_WhenTheTextIsTooLong()
    {
        // On X an emoji weighs 2 and a link 23, so 260 letters, an emoji and a link pass its 280.
        var caption = new string('a', 260) + "\U0001F337 https://ocharo.example/a-long-address-that-counts-the-same";

        var breaches = ChannelBreachFinder.Find(caption, [Image("front")], All);

        var breach = breaches.Should().ContainSingle().Which;
        breach.Channel.Should().Be(ChannelType.X);
        breach.Limit.Should().Be(ChannelLimitType.TextLength);
        breach.Maximum.Should().Be(280);
        breach.Actual.Should().Be(286);
        breach.Message.Should().Be("X takes 280 characters beside an image; this text counts 286.");
    }

    [Fact]
    public void Find_ShouldListEveryLimit_WhenAPostBreaksSeveral()
    {
        AssetModel[] images = [Image("front"), Image("card", "image/webp", 11 * 1_048_576)];

        var breaches = ChannelBreachFinder.Find(new string('a', 1025), images, [ChannelType.Telegram]);

        breaches.Select(x => (x.Limit, x.AssetId)).Should().Equal(
            (ChannelLimitType.TextLength, null),
            (ChannelLimitType.ImageCount, null),
            (ChannelLimitType.ImageFormat, "card"),
            (ChannelLimitType.ImageSize, "card"));
        breaches.Select(x => x.Message).Should().Equal(
            "Telegram takes 1024 characters beside an image; this text counts 1025.",
            "Telegram takes one image in a post; this one has 2.",
            "Telegram takes PNG and JPEG images; card.webp is another format.",
            "Telegram takes images up to 10 MB; card.webp is 11 MB.");
    }

    [Fact]
    public void Find_ShouldNameWhatIsMissing_WhenThePostIsEmpty()
    {
        ChannelBreachFinder.Find(" ", [], All).Select(x => (x.Channel, x.Limit)).Should().Equal(
            (ChannelType.Instagram, ChannelLimitType.ImageMissing),
            (ChannelType.Telegram, ChannelLimitType.TextMissing),
            (ChannelType.Whatsapp, ChannelLimitType.TextMissing),
            (ChannelType.X, ChannelLimitType.TextMissing));
    }

    private static AssetModel Image(string id, string contentType = "image/png", long bytes = 1024) =>
        new(id, $"{id}.{contentType[6..]}", contentType, bytes, "", "Test", "", "front");
}
