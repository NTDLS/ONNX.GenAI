using LocalAI.Core.Chat;
using LocalAI.Core.Formats;
using System.Text;

namespace LocalAI.Models.SmolLM
{
    /// <summary>
    /// SmolLM3's "XML tools": the Hermes conventions (&lt;tools&gt; in the system prompt, calls in &lt;tool_call&gt; tags),
    /// with its own wording under a "### Tools" heading, and results given back as plain user turns.
    /// </summary>
    public sealed class SmolLM3ToolSyntax : ToolSyntax
    {
        public static readonly SmolLM3ToolSyntax Instance = new();

        /// <summary>Starts the tool description; <see cref="SmolLM3Template"/> finds the tools by it.</summary>
        internal const string Heading = "### Tools\n\n";

        public override string Name => "SmolLM3";
        public override string StartTag => "<tool_call>";
        public override string EndTag => "</tool_call>";

        public override string DescribeTools(IReadOnlyList<ToolDefinition> tools)
        {
            var text = new StringBuilder(Heading);
            text.Append("You may call one or more functions to assist with the user query.\n");
            text.Append("You are provided with function signatures within <tools></tools> XML tags:\n\n<tools>\n");
            foreach (var tool in tools)
            {
                text.Append(ToolJson.SpacedJson(ToolJson.FunctionNode(tool))).Append('\n');
            }
            text.Append("</tools>\n\nFor each function call, return a json object with function name and arguments within <tool_call></tool_call> XML tags:\n");
            text.Append("<tool_call>\n{\"name\": <function-name>, \"arguments\": <args-json-object>}\n</tool_call>");
            return text.ToString();
        }

        public override string RenderCalls(IReadOnlyList<ToolCall> calls) => HermesToolSyntax.Instance.RenderCalls(calls);

        public override void AddResult(List<PromptTurn> turns, ChatMessage message)
            => turns.Add(new PromptTurn("user", message.Content ?? string.Empty));
    }
}
