using LocalAI.Core.Formats;
using System.Text;

namespace LocalAI.Models.Phi
{
    /// <summary>
    /// Phi-4-mini: &lt;|user|&gt; ... &lt;|end|&gt; without new lines. Phi-4-mini-reasoning thinks in &lt;think&gt; blocks.
    /// </summary>
    public sealed class Phi4Template : ChatTemplate
    {
        public static readonly Phi4Template Instance = new();

        public override string Name => "Phi4";

        public override IReadOnlyList<string> SafetyStops => PhiStops.All;

        public override void AppendTurn(StringBuilder prompt, PromptTurn turn, bool openEnded)
        {
            prompt.Append("<|").Append(turn.Role).Append("|>").Append(turn.Content);
            if (!openEnded) prompt.Append("<|end|>");
        }

        public override void AppendGenerationPrompt(StringBuilder prompt, bool disableThinking)
        {
            prompt.Append("<|assistant|>");
            if (disableThinking) prompt.Append(EmptyThinking);
        }
    }
}
