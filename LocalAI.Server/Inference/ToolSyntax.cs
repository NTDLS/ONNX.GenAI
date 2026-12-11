using LocalAI.Server.Data.Models;
using LocalAI.Server.OpenAi;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAI.Server.Inference
{
    /// <summary>
    /// The text conventions of each tool format.
    /// </summary>
    public static class ToolSyntax
    {
        /// <summary>
        /// The tag before a call. Llama 3 writes custom tool calls as bare JSON (recognized without a tag); the
        /// python tag only appears when it decides to use its built-in ipython environment.
        /// </summary>
        public static string StartTag(ToolFormat format) => format switch
        {
            ToolFormat.Phi4 => "<|tool_call|>",
            ToolFormat.Llama3 => "<|python_tag|>",
            _ => "<tool_call>"
        };

        /// <summary>The tag after a call. Llama 3 ends a call by ending its turn.</summary>
        public static string EndTag(ToolFormat format) => format switch
        {
            ToolFormat.Phi4 => "<|/tool_call|>",
            ToolFormat.Llama3 => "<|eom_id|>",
            _ => "</tool_call>"
        };

        private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, IndentSize = 4, NewLine = "\n" };

        /// <summary>
        /// The text added to the system prompt that describes the tools.
        /// </summary>
        public static string DescribeTools(ToolFormat format, IReadOnlyList<ToolDefinition> tools)
        {
            if (format == ToolFormat.Phi4)
            {
                var list = new JsonArray();
                foreach (var tool in tools)
                {
                    list.Add(new JsonObject
                    {
                        ["name"] = tool.Function.Name,
                        ["description"] = tool.Function.Description ?? string.Empty,
                        ["parameters"] = Phi4Parameters(tool.Function)
                    });
                }
                return $"<|tool|>{list.ToJsonString()}<|/tool|>";
            }

            if (format == ToolFormat.Llama3)
            {
                //Placed at the start of the first user message, as in Llama 3's own chat template.
                var llama = new StringBuilder();
                llama.Append("Given the following functions, please respond with a JSON for a function call ");
                llama.Append("with its proper arguments that best answers the given prompt.\n\n");
                llama.Append("Respond in the format {\"name\": function name, \"parameters\": dictionary of argument name and its value}.");
                llama.Append("Do not use variables.\n\n");
                foreach (var tool in tools)
                {
                    llama.Append(FunctionNode(tool).ToJsonString(Indented)).Append("\n\n");
                }
                return llama.ToString();
            }

            var text = new StringBuilder();
            text.Append("# Tools\n\nYou may call one or more functions to assist with the user query.\n\n");
            text.Append("You are provided with function signatures within <tools></tools> XML tags:\n<tools>");
            foreach (var tool in tools)
            {
                text.Append('\n').Append(FunctionNode(tool).ToJsonString());
            }
            text.Append("\n</tools>\n\n");
            text.Append("For each function call, return a json object with function name and arguments within <tool_call></tool_call> XML tags:\n");
            text.Append("<tool_call>\n{\"name\": <function-name>, \"arguments\": <args-json-object>}\n</tool_call>");
            return text.ToString();
        }

        private static JsonObject FunctionNode(ToolDefinition tool) => new()
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = tool.Function.Name,
                ["description"] = tool.Function.Description ?? string.Empty,
                ["parameters"] = ParametersNode(tool.Function)
            }
        };

        /// <summary>
        /// Phi-4-mini was trained with flat parameter descriptions ({"city": {"description": ..., "type": "str"}})
        /// rather than JSON schema, so the schema's properties are converted to that form.
        /// </summary>
        private static JsonObject Phi4Parameters(FunctionDefinition function)
        {
            var result = new JsonObject();
            if (function.Parameters is not JsonElement parameters || parameters.ValueKind != JsonValueKind.Object
                || !parameters.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
            {
                return result;
            }

            var required = new HashSet<string>();
            if (parameters.TryGetProperty("required", out var requiredList) && requiredList.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in requiredList.EnumerateArray())
                {
                    if (item.GetString() is string name) required.Add(name);
                }
            }

            foreach (var property in properties.EnumerateObject())
            {
                var entry = new JsonObject();
                var description = property.Value.TryGetProperty("description", out var d) ? d.GetString() ?? string.Empty : string.Empty;
                if (!required.Contains(property.Name)) description = (description + " (optional)").Trim();
                entry["description"] = description;
                var type = property.Value.TryGetProperty("type", out var t) ? t.GetString() : null;
                entry["type"] = type switch
                {
                    "string" => "str",
                    "integer" => "int",
                    "number" => "float",
                    "boolean" => "bool",
                    "array" => "list",
                    "object" => "dict",
                    _ => "str"
                };
                if (property.Value.TryGetProperty("default", out var defaultValue))
                {
                    entry["default"] = JsonNode.Parse(defaultValue.GetRawText());
                }
                if (property.Value.TryGetProperty("enum", out var values))
                {
                    entry["enum"] = JsonNode.Parse(values.GetRawText());
                }
                result[property.Name] = entry;
            }
            return result;
        }

        private static JsonNode ParametersNode(FunctionDefinition function)
            => function.Parameters is JsonElement parameters && parameters.ValueKind == JsonValueKind.Object
                ? JsonNode.Parse(parameters.GetRawText())!
                : new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };

        /// <summary>
        /// How an assistant message's earlier tool calls are shown to the model.
        /// </summary>
        public static string RenderCalls(ToolFormat format, IReadOnlyList<ToolCall> calls)
        {
            if (format == ToolFormat.Phi4)
            {
                var list = new JsonArray();
                foreach (var call in calls)
                {
                    list.Add(new JsonObject { ["name"] = call.Function.Name, ["arguments"] = ArgumentsNode(call.Function.Arguments) });
                }
                return $"<|tool_call|>{list.ToJsonString()}<|/tool_call|>";
            }

            if (format == ToolFormat.Llama3)
            {
                return string.Join("\n", calls.Select(call =>
                    $"{{\"name\": {JsonSerializer.Serialize(call.Function.Name)}, \"parameters\": {SpacedJson(ArgumentsNode(call.Function.Arguments))}}}"));
            }

            return string.Join("\n", calls.Select(call =>
            {
                var node = new JsonObject { ["name"] = call.Function.Name, ["arguments"] = ArgumentsNode(call.Function.Arguments) };
                return $"<tool_call>\n{node.ToJsonString()}\n</tool_call>";
            }));
        }

        /// <summary>
        /// JSON with a space after each colon and comma, the way Llama 3's chat template (Python's json.dumps) writes it.
        /// </summary>
        private static string SpacedJson(JsonNode? node)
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
                            text.Append(JsonSerializer.Serialize(key)).Append(": ");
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

        private static JsonNode? ArgumentsNode(string? arguments)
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
        /// Parses the text between the tags of a tool call into calls; null when it is not valid.
        /// </summary>
        public static List<ToolCall>? ParseBody(string body, IReadOnlyCollection<string>? knownNames = null)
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
