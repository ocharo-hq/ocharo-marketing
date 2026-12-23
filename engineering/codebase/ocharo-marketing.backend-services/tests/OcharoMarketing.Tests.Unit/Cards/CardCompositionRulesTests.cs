using AwesomeAssertions;
using OcharoMarketing.Domain.Cards;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Cards;

/// <summary>The bounds a saved recipe and a rendered card share.</summary>
public sealed class CardCompositionRulesTests
{
    [Fact]
    public void Texts_ShouldKeepTheirLengths()
    {
        CardCompositionRules.IsTitleValid(new string('a', 160)).Should().BeTrue();
        CardCompositionRules.IsTitleValid(new string('a', 161)).Should().BeFalse();
        CardCompositionRules.IsTitleValid(" ").Should().BeFalse();
        CardCompositionRules.IsTitleValid(null).Should().BeFalse();
        CardCompositionRules.IsSubtitleValid(string.Empty).Should().BeTrue();
        CardCompositionRules.IsSubtitleValid(new string('a', 200)).Should().BeTrue();
        CardCompositionRules.IsSubtitleValid(new string('a', 201)).Should().BeFalse();
        CardCompositionRules.IsSubtitleValid(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(1, 0, 0, true)]
    [InlineData(0.75, -0.12, 0.06, true)]
    [InlineData(1.05, 0.12, -0.06, true)]
    [InlineData(0.74, 0, 0, false)]
    [InlineData(1.06, 0, 0, false)]
    [InlineData(1, 0.13, 0, false)]
    [InlineData(1, 0, -0.07, false)]
    [InlineData(double.NaN, 0, 0, false)]
    [InlineData(1, double.NaN, 0, false)]
    [InlineData(1, 0, double.PositiveInfinity, false)]
    public void Framing_ShouldKeepTheGarmentInsideTheCard(double scale, double x, double y, bool expected) =>
        CardCompositionRules.IsFramingValid(scale, x, y).Should().Be(expected);
}
