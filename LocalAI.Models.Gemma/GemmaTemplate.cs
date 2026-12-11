using LocalAI.Core.Formats;
using System.Text;

namespace LocalAI.Models.Gemma
{
    /// <summary>
    /// Gemma 2 and 3: &lt;start_of_turn&gt;user\n ... &lt;end_of_turn&gt;\n after a BOS token, with "model" for the
    /// assistant and no system role.
    /// </summary>
    public sealed class GemmaTemplate : ChatTemplate
    {
        public static readonly GemmaTemplate Instance = new();

        public override string Name => "Gemma";

        public override IReadOnlyList<string> SafetyStops { get; } = ["<end_of_turn>", "<start_of_turn>", "<eos>"];

        public override string BosText => "<bos>";

        /// <summary>
        /// Gemma has no system role and expects user and model turns to alternate: the system prompt goes at the
        /// start of the first user message, later system messages become user text, and neighbouring turns of the
        /// same role are merged.
        /// </summary>
        public override List<PromptTurn> Prepare(List<PromptTurn> turns, PromptContext context)
        {
            string? system = null;
            if (turns.Count > 0 && turns[0].Role == "system")
            {
                system = turns[0].Content.Trim();
                turns.RemoveAt(0);
            }

            var result = new List<PromptTurn>();
            foreach (var turn in turns)
            {
                var role = turn.Role == "assistant" ? "assistant" : "user";
                if (result.Count > 0 && result[^1].Role == role)
                {
                    result[^1] = new PromptTurn(role, result[^1].Content.Trim() + "\n\n" + turn.Content.Trim());
                }
                else
                {
                    result.Add(new PromptTurn(role, turn.Content));
                }
            }

            if (!string.IsNullOrEmpty(system))
            {
                if (result.Count > 0 && result[0].Role == "user")
                {
                    result[0] = new PromptTurn("user", system + "\n\n" + result[0].Content.Trim());
                }
                else
                {
                    result.Insert(0, new PromptTurn("user", system));
                }
            }
            return result;
        }

        public override void AppendTurn(StringBuilder prompt, PromptTurn turn, bool openEnded)
        {
            prompt.Append("<start_of_turn>").Append(turn.Role == "assistant" ? "model" : turn.Role).Append('\n');
            if (openEnded) prompt.Append(turn.Content);
            else prompt.Append(turn.Content.Trim()).Append("<end_of_turn>\n");
        }

        public override void AppendGenerationPrompt(StringBuilder prompt, bool disableThinking)
            => prompt.Append("<start_of_turn>model\n");
    }
}
