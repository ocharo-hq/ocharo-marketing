using System.Globalization;
using System.Text.RegularExpressions;
using OcharoBlog.Application.Blog.Site;

namespace OcharoBlog.Tests.Unit;

/// <summary>Small text of the public sites keeps the 4.5:1 contrast of WCAG AA on every ground it stands on.</summary>
public sealed partial class ThemeContrastTests
{
    private const string Blog = "OcharoBlog.Site.css";
    private const string Apps = "OcharoPublications.Site.css";

    [Theory]
    [InlineData(Blog, ":root", "accent-text", "paper", "#ffffff", "#fbeee9")]
    [InlineData(Blog, ":root", "muted", "paper", "#ffffff", "#efeee7")]
    [InlineData(Apps, ":root", "accent", "paper", "#e9e5da")]
    [InlineData(Apps, ":root", "muted", "paper", "#eeeade", "#ece9e0", "#eae8df")]
    [InlineData(Apps, ".wear", "accent", "paper", "#f2dfd3")]
    [InlineData(Apps, ".wear", "muted", "paper", "#f2dfd3", "#ece9e0", "#eae8df")]
    [InlineData(Apps, ".catalogue", "accent", "paper")]
    [InlineData(Apps, ".catalogue", "muted", "paper", "#eee6d8")]
    public void SmallText_ShouldBeReadable_WhenItStandsOnItsGrounds(
        string sheet,
        string scope,
        string text,
        params string[] grounds)
    {
        var colours = Colours(sheet, scope);

        foreach (var ground in grounds)
        {
            var behind = ground.StartsWith('#') ? ground : colours[ground];
            Contrast(colours[text], behind).Should().BeGreaterThanOrEqualTo(4.5, $"{text} on {ground} in {scope}");
        }
    }

    [Theory]
    [InlineData(".story-meta>a")]
    [InlineData(".feature-tag")]
    [InlineData(".event-badge")]
    [InlineData(".text-link:hover")]
    [InlineData(".footer-links a:hover")]
    [InlineData(".back-link:hover")]
    public void BlogText_ShouldUseTheReadableAccent_WhenItIsSmall(string selector)
    {
        var rule = Regex.Match(
            Sheet(Blog),
            $"(?:^|[}},]){Regex.Escape(selector)}{{(?<body>[^}}]*)}}",
            RegexOptions.Multiline);

        rule.Success.Should().BeTrue();
        rule.Groups["body"].Value.Should().Contain("color:var(--accent-text)");
    }

    private static Dictionary<string, string> Colours(string sheet, string scope)
    {
        // A later block of the same scope overrides an earlier one.
        var colours = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match block in Regex.Matches(Sheet(sheet), $"(?:^|}}|\\s){Regex.Escape(scope)}{{(?<body>[^}}]*)}}"))
        {
            foreach (Match token in Token().Matches(block.Groups["body"].Value))
                colours[token.Groups["name"].Value] = token.Groups["value"].Value;
        }

        return colours;
    }

    private static double Contrast(string text, string ground)
    {
        var (first, second) = (Luminance(text), Luminance(ground));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(string colour)
    {
        double Channel(int start)
        {
            var value = int.Parse(colour.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }

    private static string Sheet(string name)
    {
        using var stream = typeof(SiteService).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex("--(?<name>[a-z-]+):(?<value>#[0-9a-f]{6})")]
    private static partial Regex Token();
}
