using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// "stop" may be a string or an array of strings.
    /// </summary>
    public sealed class StopConverter : JsonConverter<List<string>?>
    {
        public override List<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null:
                    return null;
                case JsonTokenType.String:
                    return [reader.GetString()!];
                case JsonTokenType.StartArray:
                    {
                        var list = new List<string>();
                        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                        {
                            if (reader.TokenType == JsonTokenType.String && reader.GetString() is string s && s.Length > 0)
                            {
                                list.Add(s);
                            }
                        }
                        return list;
                    }
                default:
                    throw new JsonException("stop must be a string or an array of strings.");
            }
        }

        public override void Write(Utf8JsonWriter writer, List<string>? value, JsonSerializerOptions options)
            => JsonSerializer.Serialize(writer, value, options);
    }
}
