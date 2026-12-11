using LocalAI.Core.Chat;
using System.Text;
using System.Text.Json.Nodes;

namespace LocalAI.Core.Formats
{
    /// <summary>
    /// The Hermes tool format, shared by many model families (Qwen2.5, Qwen3, Hermes, ...): tools in a &lt;tools&gt;
    /// block of the system prompt, calls in &lt;tool_call&gt; tags and results in &lt;tool_response&gt; tags.
    /// It is also how earlier calls are shown to models that were not trained to call tools.
    /// </summary>
    public sealed class HermesToolSyntax : ToolSyntax
    {
        public static readonly HermesToolSyntax Instance = new();

        public override string Name => "Hermes";
        public override string StartTag => "<tool_call>";
        public override string EndTag => "</tool_call>";

        public override string DescribeTools(IReadOnlyList<ToolDefinition> tools)
        {
            var text = new StringBuilder();
            text.Append("# Tools\n\nYou may call one or more functions to assist with the user query.\n\n");
            text.Append("You are provided with function signatures within <tools></tools> XML tags:\n<tools>");
            foreach (var tool in tools)
            {
                text.Append('\n').Append(ToolJson.FunctionNode(tool).ToJsonString());
            }
            text.Append("\n</tools>\n\n");
            text.Append("For each function call, return a json object with function name and arguments within <tool_call></tool_call> XML tags:\n");
            text.Append("<tool_call>\n{\"name\": <function-name>, \"arguments\": <args-json-object>}\n</tool_call>");
            return text.ToString();
        }

        public override string RenderCalls(IReadOnlyList<ToolCall> calls)
            => string.Join("\n", calls.Select(call =>
            {
                var node = new JsonObject { ["name"] = call.Function.Name, ["arguments"] = ToolJson.ArgumentsNode(call.Function.Arguments) };
                return $"<tool_call>\n{node.ToJsonString()}\n</tool_call>";
            }));

        public override void AddResult(List<PromptTurn> turns, ChatMessage message)
        {
            //Consecutive tool results share one user turn.
            var response = $"<tool_response>\n{message.Content}\n</tool_response>";
            if (turns.Count > 0 && turns[^1].Role == "user" && turns[^1].Content.EndsWith("</tool_response>", StringComparison.Ordinal))
            {
                turns[^1] = new PromptTurn("user", turns[^1].Content + "\n" + response);
            }
            else
            {
                turns.Add(new PromptTurn("user", response));
            }
        }
    }
}
