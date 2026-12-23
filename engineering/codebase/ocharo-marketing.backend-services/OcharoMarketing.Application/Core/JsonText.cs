using System.Globalization;
using System.Text;

namespace OcharoMarketing.Application.Core;

/// <summary>Reads the JSON texts the parser refuses: half of a surrogate pair, or bytes that are no UTF-8.</summary>
public static class JsonText
{
    /// <summary>Resolves the escapes of a well-formed JSON text; what the parser refuses stays in it.</summary>
    /// <param name="utf8">The text between its quotes.</param>
    public static string Unescape(ReadOnlySpan<byte> utf8)
    {
        var raw = Encoding.UTF8.GetString(utf8);
        var text = new StringBuilder(raw.Length);
        for (var place = 0; place < raw.Length; place++)
        {
            if (raw[place] != '\\')
            {
                text.Append(raw[place]);
                continue;
            }

            place++;
            if (raw[place] == 'u')
            {
                text.Append((char)ushort.Parse(
                    raw.AsSpan(place + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                place += 4;
                continue;
            }

            text.Append(raw[place] switch
            {
                'b' => '\b',
                'f' => '\f',
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                var literal => literal,
            });
        }

        return text.ToString();
    }
}
