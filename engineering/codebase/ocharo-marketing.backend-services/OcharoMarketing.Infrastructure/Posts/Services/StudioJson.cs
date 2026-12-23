using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OcharoMarketing.Infrastructure.Posts.Services;

/// <summary>Writes the canonical JSON Studio hashes a design by: sorted keys, no spaces, strings as in JS.</summary>
/// <remarks>Every .NET encoder escapes characters JavaScript leaves raw, so strings are written here.</remarks>
internal static class StudioJson
{
    /// <summary>Returns a value's canonical JSON.</summary>
    public static string Write(JsonElement value)
    {
        var json = new StringBuilder();
        Append(json, value);
        return json.ToString();
    }

    private static void Append(StringBuilder json, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                AppendObject(json, value);
                break;
            case JsonValueKind.Array:
                AppendArray(json, value);
                break;
            case JsonValueKind.String:
                AppendText(json, value.GetString()!);
                break;
            default:
                json.Append(value.GetRawText());
                break;
        }
    }

    private static void AppendObject(StringBuilder json, JsonElement value)
    {
        var separator = "";
        json.Append('{');
        foreach (var property in value.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            json.Append(separator);
            AppendText(json, property.Name);
            json.Append(':');
            Append(json, property.Value);
            separator = ",";
        }

        json.Append('}');
    }

    private static void AppendArray(StringBuilder json, JsonElement value)
    {
        var separator = "";
        json.Append('[');
        foreach (var item in value.EnumerateArray())
        {
            json.Append(separator);
            Append(json, item);
            separator = ",";
        }

        json.Append(']');
    }

    /// <summary>Appends a string with only quotes, backslashes and control characters escaped.</summary>
    private static void AppendText(StringBuilder json, string text)
    {
        json.Append('"');
        foreach (var character in text)
        {
            var escaped = character switch
            {
                '"' => "\\\"",
                '\\' => @"\\",
                '\b' => @"\b",
                '\f' => @"\f",
                '\n' => @"\n",
                '\r' => @"\r",
                '\t' => @"\t",
                < ' ' => @"\u" + ((int)character).ToString("x4", CultureInfo.InvariantCulture),
                _ => null,
            };
            if (escaped is null) json.Append(character);
            else json.Append(escaped);
        }

        json.Append('"');
    }
}
