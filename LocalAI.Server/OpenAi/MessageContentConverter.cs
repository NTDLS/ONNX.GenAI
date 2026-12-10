using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// Reads message content that is either a string or an array of content parts; writes a string.
    /// </summary>
    public sealed class MessageContentConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null:
                    return null;
                case JsonTokenType.String:
                    return reader.GetString();
                case JsonTokenType.StartArray:
                    {
                        using var document = JsonDocument.ParseValue(ref reader);
                        var text = new StringBuilder();
                        foreach (var part in document.RootElement.EnumerateArray())
                        {
                            if (part.ValueKind == JsonValueKind.String)
                            {
                                text.Append(part.GetString());
                            }
                            else if (part.ValueKind == JsonValueKind.Object
                                && part.TryGetProperty("text", out var partText) && partText.ValueKind == JsonValueKind.String)
                            {
                                text.Append(partText.GetString());
                            }
                            else if (part.ValueKind == JsonValueKind.Object && part.TryGetProperty("type", out var type)
                                && type.GetString() is string kind && kind != "text")
                            {
                                throw new JsonException($"Content parts of type '{kind}' are not supported by these models.");
                            }
                        }
                        return text.ToString();
                    }
                default:
                    throw new JsonException("Message content must be a string or an array of content parts.");
            }
        }

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
        {
            if (value == null) writer.WriteNullValue();
            else writer.WriteStringValue(value);
        }
    }
}
