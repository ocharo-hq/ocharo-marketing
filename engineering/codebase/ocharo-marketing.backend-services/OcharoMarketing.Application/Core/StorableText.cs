using System.Text;

namespace OcharoMarketing.Application.Core;

/// <summary>Finds the characters neither PostgreSQL nor JSON can hold: NUL, and half of a surrogate pair.</summary>
public static class StorableText
{
    /// <summary>What a person reads when nothing can name the character.</summary>
    public const string Refusal = "The text holds a character that cannot be stored. Remove it and try again.";

    /// <summary>Explains why a text cannot be stored, naming its first such character; null when it can.</summary>
    /// <param name="text">The text a person sent.</param>
    public static string? FindRefusal(string text)
    {
        var place = FindRefused(text, 0);
        return place < 0
            ? null
            : $"The text holds U+{(int)text[place]:X4}, a character that cannot be stored. Remove it and try again.";
    }

    /// <summary>Returns a text without the characters that cannot be stored.</summary>
    /// <param name="text">The text nobody can be asked to correct.</param>
    public static string Clean(string text)
    {
        var place = FindRefused(text, 0);
        if (place < 0) return text;

        var cleaned = new StringBuilder(text.Length);
        var start = 0;
        for (; place >= 0; place = FindRefused(text, start))
        {
            cleaned.Append(text, start, place - start);
            start = place + 1;
        }

        return cleaned.Append(text, start, text.Length - start).ToString();
    }

    private static int FindRefused(string text, int start)
    {
        while (start < text.Length)
        {
            // Passes a long plain stretch, such as a whole encoded image, in one step.
            var stretch = text.AsSpan(start).IndexOfAnyExceptInRange('\u0001', '\ud7ff');
            if (stretch < 0) return -1;

            start += stretch;
            var isPair = start + 1 < text.Length && char.IsSurrogatePair(text[start], text[start + 1]);
            if (text[start] == '\0' || !isPair && char.IsSurrogate(text[start])) return start;
            start += isPair ? 2 : 1;
        }

        return -1;
    }
}
