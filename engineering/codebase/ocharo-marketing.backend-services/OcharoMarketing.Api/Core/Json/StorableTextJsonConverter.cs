using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using OcharoMarketing.Application.Core;

namespace OcharoMarketing.Api.Core.Json;

/// <summary>Refuses a request's text that cannot be stored, so the answer names the field and the character.</summary>
internal sealed class StorableTextJsonConverter : JsonConverter<string>
{
    /// <inheritdoc />
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName)) throw new JsonException();

        string text;
        try
        {
            text = reader.GetString()!;
        }
        catch (InvalidOperationException)
        {
            // The parser refuses half of a surrogate pair, and bytes that are no UTF-8, without naming them.
            var read = JsonText.Unescape(reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan);
            throw new JsonException(StorableText.FindRefusal(read) ?? StorableText.Refusal);
        }

        return StorableText.FindRefusal(text) is { } refusal ? throw new JsonException(refusal) : text;
    }

    /// <inheritdoc />
    public override string ReadAsPropertyName(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options) => Read(ref reader, typeToConvert, options)!;

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
