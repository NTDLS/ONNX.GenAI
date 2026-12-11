using LocalAI.Core.Chat;
using LocalAI.Core.Formats;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAI.Models.Phi
{
    /// <summary>
    /// Phi-4-mini: tools in &lt;|tool|&gt; of the system prompt, calls in &lt;|tool_call|&gt; tags and results in the
    /// tool_response role.
    /// </summary>
    public sealed class Phi4ToolSyntax : ToolSyntax
    {
        public static readonly Phi4ToolSyntax Instance = new();

        public override string Name => "Phi4";
        public override string StartTag => "<|tool_call|>";
        public override string EndTag => "<|/tool_call|>";
        public override string CallSeparator => string.Empty;

        public override string DescribeTools(IReadOnlyList<ToolDefinition> tools)
        {
            var list = new JsonArray();
            foreach (var tool in tools)
            {
                list.Add(new JsonObject
                {
                    ["name"] = tool.Function.Name,
                    ["description"] = tool.Function.Description ?? string.Empty,
                    ["parameters"] = Parameters(tool.Function)
                });
            }
            return $"<|tool|>{list.ToJsonString()}<|/tool|>";
        }

        public override void AddDescription(List<PromptTurn> turns, string description)
            => AddToSystem(turns, description, string.Empty);

        public override string RenderCalls(IReadOnlyList<ToolCall> calls)
        {
            var list = new JsonArray();
            foreach (var call in calls)
            {
                list.Add(new JsonObject { ["name"] = call.Function.Name, ["arguments"] = ToolJson.ArgumentsNode(call.Function.Arguments) });
            }
            return $"<|tool_call|>{list.ToJsonString()}<|/tool_call|>";
        }

        public override void AddResult(List<PromptTurn> turns, ChatMessage message)
            => turns.Add(new PromptTurn("tool_response", message.Content ?? string.Empty));

        public override string? Prefill(bool required, string? forcedName)
        {
            if (forcedName != null) return $"{StartTag}[{{\"name\": {ToolJson.Quote(forcedName)}, \"arguments\": ";
            if (required) return StartTag;
            return null;
        }

        /// <summary>
        /// Phi-4-mini was trained with flat parameter descriptions ({"city": {"description": ..., "type": "str"}})
        /// rather than JSON schema, so the schema's properties are converted to that form.
        /// </summary>
        private static JsonObject Parameters(FunctionDefinition function)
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
    }
}
