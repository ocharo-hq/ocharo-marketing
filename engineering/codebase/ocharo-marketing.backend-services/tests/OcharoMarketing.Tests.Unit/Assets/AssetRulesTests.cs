using AwesomeAssertions;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Assets;
using SkiaSharp;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Assets;

/// <summary>What an upload may weigh and measure, and what a refused one is told.</summary>
public sealed class AssetRulesTests
{
    [Theory]
    [InlineData(26_214_400, "Choose a nonempty image smaller than 25 MB.")]
    [InlineData(1_572_864, "Choose a nonempty image smaller than 1.5 MB.")]
    public void Describe_ShouldNameTheConfiguredSize_WhenTheUploadIsRefused(long maximum, string message)
    {
        var refused = FluentActions
            .Invoking(() => AssetRules.Describe([], "a.png", "Test", "front", null, maximum))
            .Should().ThrowExactly<AppException>().Which;

        ErrorStatus.Of(refused).Should().Be(413);
        refused.Error.Message.Should().Be(message);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void Describe_ShouldRefuseAPicture_WhenItsHeaderNamesTooManyPixels(SKEncodedImageFormat format)
    {
        var refused = FluentActions
            .Invoking(() => Describe(ClaimedPicture.Of(format, 8000, 5001)))
            .Should().ThrowExactly<AppException>().Which;

        ErrorStatus.Of(refused).Should().Be(413);
        refused.Error.Message.Should().Be("Choose an image of at most 40 megapixels.");
        Describe(ClaimedPicture.Of(format, 8000, 5000)).ByteLength.Should().BePositive();
    }

    private static AssetModel Describe(byte[] bytes) =>
        AssetRules.Describe(bytes, "a.png", "Test", "front", null, 26_214_400);
}
