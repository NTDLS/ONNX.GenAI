using LocalAI.Server.Data.Models;
using LocalAI.Server.OpenAi;
using System.Text.Json;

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
                return Format switch
                {
                    ToolFormat.Phi4 => $"{StartTag}[{{\"name\": {name}, \"arguments\": ",
                    //Llama 3 writes calls without a tag.
                    ToolFormat.Llama3 => $"{{\"name\": {name}, \"parameters\": ",
                    _ => $"{StartTag}\n{{\"name\": {name}, \"arguments\": "
                };
            }
            if (Required)
            {
                return Format switch
                {
                    ToolFormat.Phi4 => StartTag,
                    ToolFormat.Llama3 => "{\"name\": \"",
                    _ => $"{StartTag}\n"
                };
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
}
