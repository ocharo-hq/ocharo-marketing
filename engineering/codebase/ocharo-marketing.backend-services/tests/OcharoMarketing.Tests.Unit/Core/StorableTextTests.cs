using AwesomeAssertions;
using OcharoMarketing.Application.Core;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Core;

/// <summary>The characters that cannot be stored are found and dropped; every other one stays.</summary>
public sealed class StorableTextTests
{
    /// <summary>In the cases below <c>&lt;</c> and <c>&gt;</c> are the halves of a pair, and <c>~</c> is NUL.</summary>
    [Theory]
    [InlineData("", "", null)]
    [InlineData("Oʻzbek ipak \ufffe\u0001\n", "Oʻzbek ipak \ufffe\u0001\n", null)]
    [InlineData("a<>b", "a<>b", null)]
    [InlineData("a~b~", "ab", "U+0000")]
    [InlineData("<", "", "U+D83E")]
    [InlineData(">a", "a", "U+DDF5")]
    [InlineData("<<>>", "<>", "U+D83E")]
    [InlineData("<~>", "", "U+D83E")]
    [InlineData("<>~", "<>", "U+0000")]
    public void Text_ShouldLoseOnlyWhatCannotBeStored(string text, string cleaned, string? named)
    {
        StorableText.Clean(Spell(text)).Should().Be(Spell(cleaned));
        if (named is null) StorableText.FindRefusal(Spell(text)).Should().BeNull();
        else StorableText.FindRefusal(Spell(text)).Should().Contain(named);
    }

    [Theory]
    [InlineData("""plain ʻ 🧵""", "plain ʻ 🧵")]
    [InlineData("""\"\\\/\b\f\n\r\t\u0041""", "\"\\/\b\f\n\r\tA")]
    [InlineData("""half \ud83e!""", "half <!")]
    [InlineData("""pair \ud83e\uDDF5""", "pair <>")]
    [InlineData("""no escape \\ud83e""", "no escape \\ud83e")]
    public void Unescape_ShouldReadWhatTheParserRefuses(string raw, string text) =>
        JsonText.Unescape(System.Text.Encoding.UTF8.GetBytes(raw))
            .Should().Be(Spell(text));

    private static string Spell(string text) =>
        text.Replace('<', '\ud83e').Replace('>', '\uddf5').Replace('~', '\0');
}
