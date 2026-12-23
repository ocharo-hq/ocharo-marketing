using AwesomeAssertions;
using OcharoMarketing.Infrastructure.Assets.Extensions;
using SkiaSharp;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Assets;

/// <summary>Covers how an image of 4 by 2 stored pixels is turned upright, for every orientation mark.</summary>
public sealed class SKEncodedOriginExtensionsTests
{
    [Theory]
    [InlineData(SKEncodedOrigin.TopLeft, 0, 0, 4, 0)]
    [InlineData(SKEncodedOrigin.TopRight, 4, 0, 0, 0)]
    [InlineData(SKEncodedOrigin.BottomRight, 4, 2, 0, 2)]
    [InlineData(SKEncodedOrigin.BottomLeft, 0, 2, 4, 2)]
    [InlineData(SKEncodedOrigin.LeftTop, 0, 0, 0, 4)]
    [InlineData(SKEncodedOrigin.RightTop, 2, 0, 2, 4)]
    [InlineData(SKEncodedOrigin.RightBottom, 2, 4, 2, 0)]
    [InlineData(SKEncodedOrigin.LeftBottom, 0, 4, 0, 0)]
    public void ToUprightMatrix_ShouldPlaceTheStoredTopEdge(
        SKEncodedOrigin origin, float leftX, float leftY, float rightX, float rightY)
    {
        var (width, height) = origin.IsTurned() ? (2, 4) : (4, 2);

        var matrix = origin.ToUprightMatrix(width, height);

        matrix.MapPoint(0, 0).Should().Be(new SKPoint(leftX, leftY));
        matrix.MapPoint(4, 0).Should().Be(new SKPoint(rightX, rightY));
    }
}
