using AwesomeAssertions;
using OcharoMarketing.Domain.Core;
using OcharoMarketing.Domain.Core.Constants;
using OcharoMarketing.Domain.Core.Enums;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Core;

/// <summary>Each posting channel's longest text, counted as the channel counts it.</summary>
public sealed class ChannelLimitsTests
{
    [Theory]
    [InlineData(ChannelType.Instagram, 2200, 2200)]
    [InlineData(ChannelType.Telegram, 4096, 1024)]
    [InlineData(ChannelType.Whatsapp, 4096, 1024)]
    [InlineData(ChannelType.X, 280, 280)]
    public void MaximumFor_ShouldTellATextFromACaption(ChannelType channel, int text, int caption)
    {
        var limits = ChannelLimits.Of(channel);

        limits.Channel.Should().Be(channel);
        limits.MaximumFor(hasPhoto: false).Should().Be(text);
        limits.MaximumFor(hasPhoto: true).Should().Be(caption);
        limits.Fits(new string('a', caption), hasPhoto: true).Should().BeTrue();
        limits.Fits(new string('a', caption + 1), hasPhoto: true).Should().BeFalse();
    }

    [Fact]
    public void Of_ShouldRefuse_WhenTheChannelTakesNoPosts()
    {
        foreach (var channel in Enum.GetValues<ChannelType>().Except(ChannelConstants.Posting))
            FluentActions.Invoking(() => ChannelLimits.Of(channel)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("Yangi", 5)]
    [InlineData("Жилет", 5)]
    [InlineData("👗", 2)]
    [InlineData("👩‍👧", 5)]
    public void Count_ShouldCountUtf16Units_WhenTheChannelIsTelegram(string text, int expected) =>
        ChannelLimits.Of(ChannelType.Telegram).Count(text).Should().Be(expected);

    [Theory]
    [InlineData("", 0)]
    [InlineData("Yangi", 5)]
    [InlineData("Жилет", 5)]
    [InlineData("O‘qish — “x”", 12)]
    [InlineData("👗", 2)]
    [InlineData("👩‍👧", 2)]
    [InlineData("❤️", 2)]
    [InlineData("🇺🇿", 2)]
    [InlineData("新", 2)]
    [InlineData("e\u0301", 1)]
    [InlineData("https://ocharo.example/a", 23)]
    [InlineData("Read https://ocharo.example/journal/let-one-piece-lead/?utm=telegram now", 32)]
    [InlineData("See ocharo.example.", 28)]
    [InlineData("a@ocharo.example", 16)]
    [InlineData("https://a.example https://b.example", 47)]
    public void Count_ShouldWeighTheText_WhenTheChannelIsX(string text, int expected) =>
        ChannelLimits.Of(ChannelType.X).Count(text).Should().Be(expected);

    [Fact]
    public void Fits_ShouldRefuseOnX_WhenEmojiWeighMoreThanTheirCount()
    {
        var limits = ChannelLimits.Of(ChannelType.X);

        limits.Fits(string.Concat(Enumerable.Repeat("❤️", 140)), hasPhoto: false).Should().BeTrue();
        limits.Fits(string.Concat(Enumerable.Repeat("❤️", 141)), hasPhoto: false).Should().BeFalse();
    }
}
