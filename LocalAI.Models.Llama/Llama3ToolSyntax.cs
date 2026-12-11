using LocalAI.Core.Chat;
using LocalAI.Core.Formats;
using System.Text;
using System.Text.Json;

namespace LocalAI.Models.Llama
{
    /// <summary>
    /// Llama 3.x: tools in the first user message, calls as bare {"name", "parameters"} JSON and results in the
    /// ipython role.
    /// </summary>
    public sealed class Llama3ToolSyntax : ToolSyntax
    {
        public static readonly Llama3ToolSyntax Instance = new();

        private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, IndentSize = 4, NewLine = "\n" };

        public override string Name => "Llama3";

        /// <summary>
        /// Custom tool calls are written as bare JSON (recognized without a tag); the python tag only appears when the
        /// model decides to use its built-in ipython environment.
        /// </summary>
        public override string StartTag => "<|python_tag|>";

        /// <summary>Llama 3 ends a call by ending its turn.</summary>
        public override string EndTag => "<|eom_id|>";

        public override string DescribeTools(IReadOnlyList<ToolDefinition> tools)
        {
            var text = new StringBuilder();
            text.Append("Given the following functions, please respond with a JSON for a function call ");
            text.Append("with its proper arguments that best answers the given prompt.\n\n");
            text.Append("Respond in the format {\"name\": function name, \"parameters\": dictionary of argument name and its value}.");
            text.Append("Do not use variables.\n\n");
            foreach (var tool in tools)
            {
                text.Append(ToolJson.FunctionNode(tool).ToJsonString(Indented)).Append("\n\n");
            }
            return text.ToString();
        }

        /// <summary>Llama 3 was trained with the tools at the start of the first user message.</summary>
        public override void AddDescription(List<PromptTurn> turns, string description)
        {
            int firstUser = turns.FindIndex(o => o.Role == "user");
            if (firstUser >= 0)
            {
                turns[firstUser] = new PromptTurn("user", description + turns[firstUser].Content.Trim());
            }
            else
            {
                base.AddDescription(turns, description);
            }
        }

        public override string RenderCalls(IReadOnlyList<ToolCall> calls)
            => string.Join("\n", calls.Select(call =>
                $"{{\"name\": {ToolJson.Quote(call.Function.Name)}, \"parameters\": {ToolJson.SpacedJson(ToolJson.ArgumentsNode(call.Function.Arguments))}}}"));

        public override void AddResult(List<PromptTurn> turns, ChatMessage message)
            => turns.Add(new PromptTurn("ipython", message.Content ?? string.Empty));

        /// <summary>Llama 3 writes calls without a tag, so the prefill is the start of the JSON.</summary>
        public override string? Prefill(bool required, string? forcedName)
        {
            if (forcedName != null) return $"{{\"name\": {ToolJson.Quote(forcedName)}, \"parameters\": ";
            if (required) return "{\"name\": \"";
            return null;
        }
    }
}
