using System.Text;

namespace LocalAI.Core.Formats
{
    /// <summary>
    /// ChatML: &lt;|im_start|&gt;role\n ... &lt;|im_end|&gt;\n, shared by many model families (Qwen2.5, Qwen3, SmolLM2, ...).
    /// Qwen3's thinking can be switched off by pre-filling an empty thinking block.
    /// </summary>
    public sealed class ChatMLTemplate : ChatTemplate
    {
        public static readonly ChatMLTemplate Instance = new();

        public override string Name => "ChatML";

        public override IReadOnlyList<string> SafetyStops { get; } = ["<|im_end|>", "<|im_start|>", "<|endoftext|>"];

        public override void AppendTurn(StringBuilder prompt, PromptTurn turn, bool openEnded)
        {
            prompt.Append("<|im_start|>").Append(turn.Role).Append('\n').Append(turn.Content);
            if (!openEnded) prompt.Append("<|im_end|>\n");
        }

        public override void AppendGenerationPrompt(StringBuilder prompt, bool disableThinking)
        {
            prompt.Append("<|im_start|>assistant\n");
            if (disableThinking) prompt.Append(EmptyThinking);
        }
    }
}
