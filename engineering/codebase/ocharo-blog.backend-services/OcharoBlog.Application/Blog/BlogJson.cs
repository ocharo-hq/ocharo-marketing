using System.Text.Json;
using System.Text.Json.Serialization;

namespace OcharoBlog.Application.Blog;

/// <summary>One serializer configuration for stored documents and exports.</summary>
/// <remarks>Text is read without the characters XML cannot hold: an earlier release stored them.</remarks>
public static class BlogJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new StoredTextConverter() },
    };

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Read<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options)
            ?? throw new InvalidOperationException($"Stored {typeof(T).Name} is empty.");

    /// <summary>Reads a stored text through <see cref="XmlText.Strip"/>.</summary>
    private sealed class StoredTextConverter : JsonConverter<string>
    {
        /// <inheritdoc />
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return XmlText.Strip(reader.GetString()!);
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value);
        }
    }
}
