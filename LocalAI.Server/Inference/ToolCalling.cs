using LocalAI.Server.Data.Models;
using LocalAI.Server.OpenAi;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAI.Server.Inference
{
    /// <summary>
    /// What a request asked for with "tool_choice".
    /// </summary>
    public sealed class ToolPlan
    {
        public ToolFormat Format { get; init; }
        public IReadOnlyList<ToolDefinition> Tools { get; init; } = [];
        /// <summary>The model must call a tool.</summary>
        public bool Required { get; init; }
        /// <summary>The model must call this tool.</summary>
        public string? ForcedName { get; init; }

        public string StartTag => ToolSyntax.StartTag(Format);
        public string EndTag => ToolSyntax.EndTag(Format);

        /// <summary>
        /// Text placed at the start of the assistant's reply so the model has to write a call.
        /// </summary>
        public string? Prefill()
        {
            if (ForcedName != null)
            {
                var name = JsonSerializer.Serialize(ForcedName);
                return Format == ToolFormat.Phi4
                    ? $"{StartTag}[{{\"name\": {name}, \"arguments\": "
                    : $"{StartTag}\n{{\"name\": {name}, \"arguments\": ";
            }
            if (Required)
            {
                return Format == ToolFormat.Phi4 ? StartTag : $"{StartTag}\n";
            }
            return null;
        }

        /// <summary>
        /// Builds the plan for a request; null when no tools are offered.
        /// </summary>
        public static ToolPlan? From(ModelProfile profile, ChatCompletionRequest request)
        {
            var tools = request.Tools?.Where(o => o.Type == "function" && !string.IsNullOrWhiteSpace(o.Function?.Name)).ToList() ?? [];
            if (tools.Count == 0) return null;

            string mode = "auto";
            string? forced = null;
            if (request.ToolChoice is JsonElement choice)
            {
                if (choice.ValueKind == JsonValueKind.String)
                {
                    mode = choice.GetString() ?? "auto";
                }
                else if (choice.ValueKind == JsonValueKind.Object
                    && choice.TryGetProperty("function", out var function)
                    && function.TryGetProperty("name", out var name))
                {
                    mode = "function";
                    forced = name.GetString();
                    if (!tools.Any(o => o.Function.Name == forced))
                        throw new BadRequestException($"tool_choice names the tool '{forced}', which is not in 'tools'.", "tool_choice");
                }
            }

            if (mode == "none") return null;
            if (mode is not ("auto" or "required" or "function"))
                throw new BadRequestException("tool_choice must be none, auto, required or a function.", "tool_choice");

            if (profile.ToolFormat == ToolFormat.None)
                throw new BadRequestException($"The model '{profile.Id}' was not trained to call tools.", "tools");

            return new ToolPlan
            {
                Format = profile.ToolFormat,
                Tools = tools,
                Required = mode == "required",
                ForcedName = forced
            };
        }
    }

    /// <summary>
    /// The text conventions of each tool format.
    /// </summary>
    public static class ToolSyntax
    {
        public static string StartTag(ToolFormat format) => format == ToolFormat.Phi4 ? "<|tool_call|>" : "<tool_call>";
        public static string EndTag(ToolFormat format) => format == ToolFormat.Phi4 ? "<|/tool_call|>" : "</tool_call>";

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

            var text = new StringBuilder();
            text.Append("# Tools\n\nYou may call one or more functions to assist with the user query.\n\n");
            text.Append("You are provided with function signatures within <tools></tools> XML tags:\n<tools>");
            foreach (var tool in tools)
            {
                var node = new JsonObject
                {
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = tool.Function.Name,
                        ["description"] = tool.Function.Description ?? string.Empty,
                        ["parameters"] = ParametersNode(tool.Function)
                    }
                };
                text.Append('\n').Append(node.ToJsonString());
            }
            text.Append("\n</tools>\n\n");
            text.Append("For each function call, return a json object with function name and arguments within <tool_call></tool_call> XML tags:\n");
            text.Append("<tool_call>\n{\"name\": <function-name>, \"arguments\": <args-json-object>}\n</tool_call>");
            return text.ToString();
        }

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

            return string.Join("\n", calls.Select(call =>
            {
                var node = new JsonObject { ["name"] = call.Function.Name, ["arguments"] = ArgumentsNode(call.Function.Arguments) };
                return $"<tool_call>\n{node.ToJsonString()}\n</tool_call>";
            }));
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

    /// <summary>
    /// Finds tool calls in streamed content. Text outside the tags passes through; complete calls are returned.
    /// Text that looks like a call but cannot be parsed is passed through as content.
    /// A reply that is only a JSON call without the tags (some small models skip them) is also recognized,
    /// but only when it names one of the offered tools; such replies are held back until they end.
    /// </summary>
    public sealed class ToolCallParser
    {
        private readonly string _start;
        private readonly string _end;
        private readonly HashSet<string> _names;
        private readonly StringBuilder _pending = new();
        private bool _inside;
        private bool _candidate;
        private bool _contentStarted;

        public List<ToolCall> Calls { get; } = [];

        public ToolCallParser(ToolPlan plan)
        {
            _start = plan.StartTag;
            _end = plan.EndTag;
            _names = [.. plan.Tools.Select(o => o.Function.Name)];

            //A pre-filled reply starts inside a call; the parser sees the prefill as if the model wrote it.
            var prefill = plan.Prefill();
            if (prefill != null)
            {
                _inside = true;
                _pending.Append(prefill[_start.Length..]);
            }
        }

        public (string Content, List<ToolCall> NewCalls) Push(string text)
        {
            _pending.Append(text);
            var content = new StringBuilder();
            var calls = new List<ToolCall>();

            while (true)
            {
                var buffer = _pending.ToString();

                if (_candidate)
                {
                    //A bare JSON reply: wait for the end, unless the tags show up after all.
                    var tagged = buffer.IndexOf(_start, StringComparison.Ordinal);
                    if (tagged < 0) break;
                    _candidate = false;
                    content.Append(buffer[..tagged]);
                    _inside = true;
                    Reset(buffer[(tagged + _start.Length)..]);
                    continue;
                }

                if (!_inside)
                {
                    if (!_contentStarted && Calls.Count == 0)
                    {
                        var trimmed = buffer.TrimStart();
                        if (trimmed.Length == 0) break;
                        if (trimmed[0] is '{' or '[' || trimmed.StartsWith('`'))
                        {
                            _candidate = true;
                            continue;
                        }
                    }

                    var start = buffer.IndexOf(_start, StringComparison.Ordinal);
                    if (start >= 0)
                    {
                        content.Append(buffer[..start]);
                        _inside = true;
                        Reset(buffer[(start + _start.Length)..]);
                        continue;
                    }
                    int hold = ReasoningParser.PartialSuffixLength(buffer, _start);
                    content.Append(buffer[..(buffer.Length - hold)]);
                    Reset(buffer[(buffer.Length - hold)..]);
                    break;
                }

                var end = buffer.IndexOf(_end, StringComparison.Ordinal);
                if (end < 0) break;

                var body = buffer[..end];
                var parsed = ToolSyntax.ParseBody(body);
                if (parsed != null)
                {
                    calls.AddRange(parsed);
                    Calls.AddRange(parsed);
                }
                else
                {
                    content.Append(_start).Append(body).Append(_end);
                }
                _inside = false;
                Reset(buffer[(end + _end.Length)..]);
            }

            var result = Calls.Count > 0 ? content.ToString().Trim() : content.ToString();
            if (result.Trim().Length > 0) _contentStarted = true;
            return (result, calls);
        }

        /// <summary>
        /// Ends the stream. A call whose closing tag never came is still parsed when its JSON is complete.
        /// </summary>
        public (string Content, List<ToolCall> NewCalls) Flush()
        {
            var buffer = _pending.ToString();
            _pending.Clear();

            if (_candidate)
            {
                _candidate = false;
                var bare = ToolSyntax.ParseBody(buffer, _names);
                if (bare != null)
                {
                    Calls.AddRange(bare);
                    return (string.Empty, bare);
                }
                return (buffer, []);
            }

            if (!_inside) return (buffer, []);

            _inside = false;
            var parsed = ToolSyntax.ParseBody(buffer);
            if (parsed != null)
            {
                Calls.AddRange(parsed);
                return (string.Empty, parsed);
            }
            return (_start + buffer, []);
        }

        private void Reset(string text)
        {
            _pending.Clear();
            _pending.Append(text);
        }
    }
}
