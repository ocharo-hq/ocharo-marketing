using System.Text.RegularExpressions;

namespace OcharoBlog.Tests.E2E;

/// <summary>Covers how a public page reaches the fonts its styles import, for they hold back its first paint.</summary>
public sealed partial class PublicFontTests
{
    [Theory]
    [InlineData("/atlas/")]
    [InlineData("/wear/")]
    [InlineData("/catalogue/")]
    public async Task AppPage_ShouldOpenEveryFontHostBeforeItsStyles_WhenTheStylesImportFonts(string path)
    {
        await using var harness = new BlogHarness();
        using var client = harness.Anonymous();

        var page = await client.GetStringAsync(path);
        var styles = await client.GetStringAsync($"{path}site.css");

        var import = Import().Match(styles).Groups["url"].Value;
        import.Should().Contain("display=swap");
        var opened = Preconnect().Matches(page).Select(match => match.Groups["host"].Value);
        opened.Should().Equal(new Uri(import).GetLeftPart(UriPartial.Authority), "https://fonts.gstatic.com");
        page.IndexOf("rel=\"preconnect\"", StringComparison.Ordinal)
            .Should().BeLessThan(page.IndexOf("rel=\"stylesheet\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BlogPage_ShouldNameNoFontHost_WhenItsStylesImportNone()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Anonymous();

        (await client.GetStringAsync("/")).Should().NotContain("rel=\"preconnect\"");
        (await client.GetStringAsync("/site.css")).Should().NotContain("@import");
    }

    [GeneratedRegex("""@import url\('(?<url>[^']+)'\)""")]
    private static partial Regex Import();

    [GeneratedRegex("""<link rel="preconnect" href="(?<host>[^"]+)"(?: crossorigin)?>""")]
    private static partial Regex Preconnect();
}
