using LocalAI.Core.Formats;
using System.Globalization;
using System.Text;

namespace LocalAI.Models.SmolLM
{
    /// <summary>
    /// SmolLM3: ChatML turns after a system turn that always carries metadata (knowledge cut-off, today's date and
    /// the reasoning mode, "/think" or "/no_think"), then the system prompt ("Custom Instructions") and the tools.
    /// Without thinking, every assistant turn starts with an empty thinking block.
    /// The system prompt itself comes from the caller (the server stores SmolLM3's own prompts in the SystemPrompt table).
    /// </summary>
    public sealed class SmolLM3Template : ChatTemplate
    {
        public static readonly SmolLM3Template Instance = new();

        private const string NoThinking = "<think>\n\n</think>\n";

        public override string Name => "SmolLM3";

        public override IReadOnlyList<string> SafetyStops { get; } = ["<|im_end|>", "<|im_start|>", "<|end_of_text|>", "<|eot_id|>"];

        public override List<PromptTurn> Prepare(List<PromptTurn> turns, PromptContext context)
        {
            string system = string.Empty;
            if (turns.Count > 0 && turns[0].Role == "system")
            {
                system = turns[0].Content;
                turns.RemoveAt(0);
            }

            //The tool syntax adds the tools to the end of the system prompt, under their own heading.
            string tools = string.Empty;
            int toolsAt = system.IndexOf(SmolLM3ToolSyntax.Heading, StringComparison.Ordinal);
            if (toolsAt >= 0)
            {
                tools = system[toolsAt..].Trim();
                system = system[..toolsAt];
            }
            system = system.Trim();

            var header = new StringBuilder();
            header.Append("## Metadata\n\n");
            header.Append("Knowledge Cutoff Date: June 2025\n");
            header.Append("Today Date: ").Append(DateTime.Now.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture)).Append('\n');
            header.Append("Reasoning Mode: ").Append(context.DisableThinking ? "/no_think" : "/think").Append("\n\n");
            header.Append("## Custom Instructions\n\n");
            if (system.Length > 0) header.Append(system).Append("\n\n");
            if (tools.Length > 0) header.Append(tools).Append("\n\n");

            var result = new List<PromptTurn> { new("system", header.ToString()) };
            foreach (var turn in turns)
            {
                if (turn.Role == "assistant")
                {
                    var content = turn.Content.TrimStart('\n');
                    result.Add(new PromptTurn("assistant", context.DisableThinking ? NoThinking + content : content));
                }
                else
                {
                    //SmolLM3 has no tool role, and later system messages become user text.
                    result.Add(new PromptTurn("user", turn.Content));
                }
            }
            return result;
        }

        public override void AppendTurn(StringBuilder prompt, PromptTurn turn, bool openEnded)
        {
            prompt.Append("<|im_start|>").Append(turn.Role).Append('\n').Append(turn.Content);
            if (!openEnded) prompt.Append("<|im_end|>\n");
        }

        public override void AppendGenerationPrompt(StringBuilder prompt, bool disableThinking)
        {
            prompt.Append("<|im_start|>assistant\n");
            if (disableThinking) prompt.Append(NoThinking);
        }
    }
}
