using System.Text.RegularExpressions;
using OcharoBlog.Application.Blog.Site;

namespace OcharoBlog.Tests.Unit;

/// <summary>Every control of the public sites shows the theme's own focus ring, never the browser's hairline.</summary>
public sealed class ThemeFocusTests
{
    [Theory]
    [InlineData("OcharoBlog.Site.css", "a", "button", "summary")]
    [InlineData("OcharoPublications.Site.css", "a", "button", "input", "select", "textarea")]
    public void Control_ShouldShowTheThemeRing_WhenItHasFocus(string sheet, params string[] controls)
    {
        using var stream = typeof(SiteService).Assembly.GetManifestResourceStream(sheet)!;
        using var reader = new StreamReader(stream);
        var ringed = Regex.Matches(reader.ReadToEnd(), @"(?<selectors>[^{}]+)\{outline:3px solid[^}]*\}")
            .SelectMany(rule => rule.Groups["selectors"].Value.Split(',', StringSplitOptions.TrimEntries))
            .Select(selector => selector.Split(' ')[^1])
            .ToList();

        foreach (var control in controls) ringed.Should().Contain($"{control}:focus-visible");
    }
}
