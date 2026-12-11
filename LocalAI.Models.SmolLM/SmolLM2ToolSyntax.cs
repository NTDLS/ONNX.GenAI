using LocalAI.Core.Chat;
using LocalAI.Core.Formats;
using System.Text;
using System.Text.Json.Nodes;

namespace LocalAI.Models.SmolLM
{
    /// <summary>
    /// SmolLM2-Instruct (from its instructions_function_calling.md): a strict system prompt that lists the tools as one
    /// JSON array in &lt;tools&gt;, and calls written as a JSON array in &lt;tool_call&gt; tags ("[]" when no tool fits).
    /// The model was not shown tool results, so they are given back as user turns.
    /// </summary>
    public sealed class SmolLM2ToolSyntax : ToolSyntax
    {
        public static readonly SmolLM2ToolSyntax Instance = new();

        public override string Name => "SmolLM2";
        public override string StartTag => "<tool_call>";
        public override string EndTag => "</tool_call>";

        public override string DescribeTools(IReadOnlyList<ToolDefinition> tools)
        {
            var list = new JsonArray();
            foreach (var tool in tools) list.Add(ToolJson.FunctionNode(tool));

            var text = new StringBuilder();
            text.Append("You are an expert in composing functions. You are given a question and a set of possible functions. \n");
            text.Append("Based on the question, you will need to make one or more function/tool calls to achieve the purpose. \n");
            text.Append("If none of the functions can be used, point it out and refuse to answer. \n");
            text.Append("If the given question lacks the parameters required by the function, also point it out.\n\n");
            text.Append("You have access to the following tools:\n<tools>").Append(ToolJson.SpacedJson(list)).Append("</tools>\n\n");
            text.Append("The output MUST strictly adhere to the following format, and NO other text MUST be included.\n");
            text.Append("The example format is as follows. Please make sure the parameter type is correct. If no function call is needed, please make the tool calls an empty list '[]'.\n");
            text.Append("<tool_call>[\n{\"name\": \"func_name1\", \"arguments\": {\"argument1\": \"value1\", \"argument2\": \"value2\"}},\n... (more tool calls as required)\n]</tool_call>");
            return text.ToString();
        }

        /// <summary>
        /// The model was trained with this prompt as the whole system message; a system prompt of the caller's is kept before it.
        /// </summary>
        public override void AddDescription(List<PromptTurn> turns, string description)
            => AddToSystem(turns, description, "\n\n");

        public override string RenderCalls(IReadOnlyList<ToolCall> calls)
        {
            var list = new JsonArray();
            foreach (var call in calls)
            {
                list.Add(new JsonObject { ["name"] = call.Function.Name, ["arguments"] = ToolJson.ArgumentsNode(call.Function.Arguments) });
            }
            return $"<tool_call>{ToolJson.SpacedJson(list)}</tool_call>";
        }

        public override void AddResult(List<PromptTurn> turns, ChatMessage message)
            => turns.Add(new PromptTurn("user", $"Tool result{(message.Name != null ? $" ({message.Name})" : string.Empty)}:\n{message.Content}"));

        public override string? Prefill(bool required, string? forcedName)
        {
            if (forcedName != null) return $"{StartTag}[\n{{\"name\": {ToolJson.Quote(forcedName)}, \"arguments\": ";
            if (required) return $"{StartTag}[\n";
            return null;
        }
    }
}
