using LocalAI.Core.Formats;
using System.Text;

namespace LocalAI.Models.Phi
{
    /// <summary>
    /// Phi-3: &lt;|user|&gt;\n ... &lt;|end|&gt;\n
    /// </summary>
    public sealed class Phi3Template : ChatTemplate
    {
        public static readonly Phi3Template Instance = new();

        public override string Name => "Phi3";

        public override IReadOnlyList<string> SafetyStops => PhiStops.All;

        public override void AppendTurn(StringBuilder prompt, PromptTurn turn, bool openEnded)
        {
            prompt.Append("<|").Append(turn.Role).Append("|>\n").Append(turn.Content);
            if (!openEnded) prompt.Append("<|end|>\n");
        }

        public override void AppendGenerationPrompt(StringBuilder prompt, bool disableThinking)
            => prompt.Append("<|assistant|>\n");
    }
}
