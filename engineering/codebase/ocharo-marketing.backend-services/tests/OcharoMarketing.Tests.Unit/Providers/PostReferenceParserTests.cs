using AwesomeAssertions;
using OcharoMarketing.Infrastructure.Providers.Parsers;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Providers;

/// <summary>Reads the post an operator names by address or id.</summary>
public sealed class PostReferenceParserTests
{
    [Theory]
    [InlineData("telegram", "71", "71", null)]
    [InlineData("telegram", " https://t.me/ocharo/71 ", "71", "https://t.me/ocharo/71")]
    [InlineData("telegram", "https://t.me/s/ocharo/71", "71", "https://t.me/s/ocharo/71")]
    [InlineData("telegram", "https://t.me/c/1234567/71?single", "71", "https://t.me/c/1234567/71")]
    [InlineData("x", "1790000000000000001", "1790000000000000001", null)]
    [InlineData("x", "https://x.com/ocharo/status/9001?s=20", "9001", "https://x.com/ocharo/status/9001")]
    [InlineData("x", "https://twitter.com/ocharo/status/9001/photo/1", "9001",
        "https://twitter.com/ocharo/status/9001/photo/1")]
    [InlineData("x", "https://x.com/i/web/status/9001", "9001", "https://x.com/i/web/status/9001")]
    [InlineData("telegram", "https://t.me/Ocharo/71", "71", "https://t.me/Ocharo/71")]
    [InlineData("x", "https://x.com/i/status/9001", "9001", "https://x.com/i/status/9001")]
    public void TryParse_ShouldNameThePost_WhenTheTextIsItsAddressOrId(
        string provider,
        string text,
        string id,
        string? url)
    {
        PostReferenceParser.TryParse(provider, "-1001234567", ["ocharo"], text, out var post).Should().BeTrue();

        post.Id.Should().Be(id);
        post.Url.Should().Be(url);
    }

    [Theory]
    [InlineData("telegram", null)]
    [InlineData("telegram", "")]
    [InlineData("telegram", "0")]
    [InlineData("telegram", "-71")]
    [InlineData("telegram", "071")]
    [InlineData("telegram", "http://t.me/ocharo/71")]
    [InlineData("telegram", "https://t.me/ocharo")]
    [InlineData("telegram", "https://t.me/c/7654321/71")]
    [InlineData("telegram", "https://x.com/ocharo/status/9001")]
    [InlineData("telegram", "https://t.me/another_channel/71")]
    [InlineData("telegram", "https://t.me/s/another_channel/71")]
    [InlineData("x", "https://x.com/another_account/status/9001")]
    [InlineData("x", "https://x.com/ocharo")]
    [InlineData("x", "https://x.com.example/ocharo/status/9001")]
    [InlineData("x", "https://t.me/ocharo/71")]
    [InlineData("instagram", "71")]
    public void TryParse_ShouldRefuse_WhenTheTextNamesNoPostOfTheChannel(string provider, string? text)
    {
        PostReferenceParser.TryParse(provider, "-1001234567", ["ocharo"], text, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("telegram", "https://t.me/ocharo/71", false)]
    [InlineData("telegram", "https://t.me/c/1234567/71", true)]
    [InlineData("telegram", "71", true)]
    [InlineData("x", "https://x.com/ocharo/status/9001", false)]
    [InlineData("x", "9001", true)]
    public void TryParse_ShouldTakeOnlyAnIdOrAPrivateAddress_WhenThePublicNameIsUnknown(
        string provider,
        string text,
        bool isTaken)
    {
        PostReferenceParser.TryParse(provider, "-1001234567", [], text, out _).Should().Be(isTaken);
    }
}
