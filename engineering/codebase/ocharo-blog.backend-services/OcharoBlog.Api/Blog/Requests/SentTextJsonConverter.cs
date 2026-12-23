using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace OcharoBlog.Api.Blog.Requests;

/// <summary>Reads half of a surrogate pair as it was sent, so the save can name the field that holds it.</summary>
/// <remarks>The framework's own reader refuses such a body with no word a person could act on.</remarks>
internal sealed class SentTextJsonConverter : JsonConverter<string>
{
    /// <inheritdoc />
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        try
        {
            return reader.GetString();
        }
        catch (InvalidOperationException) when (reader.TokenType == JsonTokenType.String)
        {
            var sent = reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan;
            // Bytes that are no UTF-8 stay refused: decoded, they would be saved as other characters.
            if (!Utf8.IsValid(sent)) throw;
            return Unescape(Encoding.UTF8.GetString(sent));
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }

    /// <summary>Undoes JSON's escapes, which the reader has checked already.</summary>
    private static string Unescape(string raw)
    {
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
                    raw.AsSpan(place + 1, 4),
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture));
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
                var other => other,
            });
        }

        return text.ToString();
    }
}
