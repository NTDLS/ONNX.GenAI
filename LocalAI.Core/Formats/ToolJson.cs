using LocalAI.Core.Chat;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAI.Core.Formats
{
    /// <summary>
    /// JSON helpers shared by the tool syntaxes: building tool descriptions and parsing the calls a model writes.
    /// </summary>
    public static class ToolJson
    {
        /// <summary>A JSON string literal.</summary>
        public static string Quote(string value) => JsonSerializer.Serialize(value);

        /// <summary>{"type": "function", "function": {"name", "description", "parameters"}}</summary>
        public static JsonObject FunctionNode(ToolDefinition tool) => new()
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = tool.Function.Name,
                ["description"] = tool.Function.Description ?? string.Empty,
                ["parameters"] = ParametersNode(tool.Function)
            }
        };

        /// <summary>The function's JSON schema, or an empty object schema when it has none.</summary>
        public static JsonNode ParametersNode(FunctionDefinition function)
            => function.Parameters is JsonElement parameters && parameters.ValueKind == JsonValueKind.Object
                ? JsonNode.Parse(parameters.GetRawText())!
                : new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };

        /// <summary>A call's arguments as JSON; text that is not JSON is kept as a string.</summary>
        public static JsonNode? ArgumentsNode(string? arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments)) return new JsonObject();
            try
            {
                return JsonNode.Parse(arguments);
            }
            catch (JsonException)
            {
                return JsonValue.Create(arguments);
            }
        }

        /// <summary>
        /// JSON with a space after each colon and comma, the way Python's json.dumps (used by many chat templates) writes it.
        /// </summary>
        public static string SpacedJson(JsonNode? node)
        {
            var text = new StringBuilder();
            Write(node);
            return text.ToString();

            void Write(JsonNode? value)
            {
                switch (value)
                {
                    case JsonObject obj:
                        text.Append('{');
                        bool first = true;
                        foreach (var (key, item) in obj)
                        {
                            if (!first) text.Append(", ");
                            first = false;
                            text.Append(Quote(key)).Append(": ");
                            Write(item);
                        }
                        text.Append('}');
                        break;
                    case JsonArray array:
                        text.Append('[');
                        for (int i = 0; i < array.Count; i++)
                        {
                            if (i > 0) text.Append(", ");
                            Write(array[i]);
                        }
                        text.Append(']');
                        break;
                    case null:
                        text.Append("null");
                        break;
                    default:
                        text.Append(value.ToJsonString());
                        break;
                }
            }
        }

        /// <summary>
        /// Parses the text between the tags of a tool call into calls; null when it is not valid.
        /// Accepts one call or an array, with the arguments under "arguments" or "parameters".
        /// </summary>
        public static List<ToolCall>? ParseCalls(string body, IReadOnlyCollection<string>? knownNames = null)
        {
            body = body.Trim();
            if (body.StartsWith("```"))
            {
                body = body.Trim('`').Trim();
                if (body.StartsWith("json", StringComparison.OrdinalIgnoreCase)) body = body[4..].Trim();
            }

            //Small models sometimes add stray characters after the JSON (e.g. an extra brace); use the first complete value.
            var json = FirstJsonValue(body);
            if (json == null) return null;

            JsonNode? node;
            try
            {
                node = JsonNode.Parse(json);
            }
            catch (JsonException)
            {
                return null;
            }

            var items = node switch
            {
                JsonArray array => array.ToList(),
                JsonObject single => [single],
                _ => []
            };

            var calls = new List<ToolCall>();
            foreach (var item in items)
            {
                if (item is not JsonObject obj) return null;
                var name = obj["name"]?.GetValueKind() == JsonValueKind.String ? obj["name"]!.GetValue<string>() : null;
                if (string.IsNullOrWhiteSpace(name)) return null;
                if (knownNames != null && !knownNames.Contains(name)) return null;
                //An object with a description is the model repeating a tool definition, not calling it.
                if (obj.ContainsKey("description")) return null;

                var arguments = obj["arguments"] ?? obj["parameters"];
                string argumentsText = arguments switch
                {
                    null => "{}",
                    JsonValue value when value.GetValueKind() == JsonValueKind.String => value.GetValue<string>(),
                    _ => arguments.ToJsonString()
                };

                calls.Add(new ToolCall
                {
                    Id = $"call_{Guid.NewGuid():N}"[..29],
                    Type = "function",
                    Function = new FunctionCall { Name = name, Arguments = argumentsText }
                });
            }

            return calls.Count > 0 ? calls : null;
        }

        /// <summary>
        /// The first balanced JSON object or array in the text (strings and escapes are respected); null when there is none.
        /// </summary>
        public static string? FirstJsonValue(string text)
        {
            int start = text.IndexOfAny(['{', '[']);
            if (start < 0) return null;

            int depth = 0;
            bool inString = false, escaped = false;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                switch (c)
                {
                    case '"': inString = true; break;
                    case '{': case '[': depth++; break;
                    case '}': case ']':
                        if (--depth == 0) return text[start..(i + 1)];
                        break;
                }
            }
            return null;
        }
    }
}
