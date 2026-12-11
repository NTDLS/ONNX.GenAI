using LocalAI.Core.Formats;
using System.Globalization;
using System.Text;

namespace LocalAI.Models.Llama
{
    /// <summary>
    /// Llama 3.x: &lt;|start_header_id|&gt;role&lt;|end_header_id|&gt;\n\n ... &lt;|eot_id|&gt;, after a BOS token.
    /// </summary>
    public sealed class Llama3Template : ChatTemplate
    {
        public static readonly Llama3Template Instance = new();

        public override string Name => "Llama3";

        public override IReadOnlyList<string> SafetyStops { get; } =
            ["<|eot_id|>", "<|eom_id|>", "<|start_header_id|>", "<|end_header_id|>", "<|end_of_text|>"];

        public override string BosText => "<|begin_of_text|>";

        /// <summary>
        /// Llama 3 always starts with a system turn that carries its knowledge cut-off and today's date
        /// (and, when tools are offered, the ipython environment), followed by the system prompt.
        /// </summary>
        public override List<PromptTurn> Prepare(List<PromptTurn> turns, PromptContext context)
        {
            var header = new StringBuilder();
            if (context.ToolsOffered) header.Append("Environment: ipython\n");
            header.Append("Cutting Knowledge Date: December 2023\n");
            header.Append("Today Date: ").Append(DateTime.Now.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)).Append("\n\n");

            if (turns.Count > 0 && turns[0].Role == "system")
            {
                turns[0] = new PromptTurn("system", header + turns[0].Content.Trim());
            }
            else
            {
                turns.Insert(0, new PromptTurn("system", header.ToString()));
            }
            for (int i = 1; i < turns.Count; i++)
            {
                if (turns[i].Role == "system") turns[i] = new PromptTurn("system", turns[i].Content.Trim());
            }
            return turns;
        }

        public override void AppendTurn(StringBuilder prompt, PromptTurn turn, bool openEnded)
        {
            prompt.Append("<|start_header_id|>").Append(turn.Role).Append("<|end_header_id|>\n\n");
            //The system turn keeps the blank line that ends its header when there is no system prompt.
            if (openEnded) prompt.Append(turn.Content);
            else prompt.Append(turn.Role == "system" ? turn.Content : turn.Content.Trim()).Append("<|eot_id|>");
        }

        public override void AppendGenerationPrompt(StringBuilder prompt, bool disableThinking)
            => prompt.Append("<|start_header_id|>assistant<|end_header_id|>\n\n");
    }
}
