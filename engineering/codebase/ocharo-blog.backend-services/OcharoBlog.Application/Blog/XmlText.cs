using System.Globalization;
using System.Text;
using System.Xml;

namespace OcharoBlog.Application.Blog;

/// <summary>Finds the characters XML cannot hold: most controls, U+FFFE, U+FFFF and halves of a pair.</summary>
public static class XmlText
{
    /// <summary>Finds the first character XML cannot hold.</summary>
    /// <param name="text">The text to look through.</param>
    /// <returns>The character's name, such as <c>U+000B</c>; none in text a feed can carry.</returns>
    public static string? FindForbidden(string? text)
    {
        var place = text is null ? -1 : IndexOfForbidden(text, 0);
        return place < 0 ? null : "U+" + ((int)text![place]).ToString("X4", CultureInfo.InvariantCulture);
    }

    /// <summary>Returns a text without the characters XML cannot hold.</summary>
    /// <param name="text">The text to clean.</param>
    public static string Strip(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var place = IndexOfForbidden(text, 0);
        if (place < 0) return text;

        var kept = new StringBuilder(text.Length);
        var start = 0;
        while (place >= 0)
        {
            kept.Append(text, start, place - start);
            start = place + 1;
            place = IndexOfForbidden(text, start);
        }

        return kept.Append(text, start, text.Length - start).ToString();
    }

    private static int IndexOfForbidden(string text, int start)
    {
        for (var place = start; place < text.Length; place++)
        {
            if (XmlConvert.IsXmlChar(text[place])) continue;
            var isPair = place + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[place + 1], text[place]);
            if (!isPair) return place;
            place++;
        }

        return -1;
    }
}
