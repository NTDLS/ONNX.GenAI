using System.Text;

namespace LocalAI.Core.Formats
{
    /// <summary>
    /// The prompt format a model family was trained with. Model family libraries derive from this class;
    /// <see cref="PromptBuilder"/> does the work that every format shares.
    /// </summary>
    public abstract class ChatTemplate
    {
        /// <summary>The name the format is registered and stored under (e.g. "ChatML").</summary>
        public abstract string Name { get; }

        /// <summary>Text that must never appear in a completion; generation stops if the model emits it.</summary>
        public abstract IReadOnlyList<string> SafetyStops { get; }

        /// <summary>
        /// The text of the BOS token the prompt must start with. It is only added when the tokenizer does not add it
        /// while encoding (see <see cref="Inference.LoadedModel.BosText"/>). Empty when the format needs none.
        /// </summary>
        public virtual string BosText => string.Empty;

        /// <summary>
        /// Adjusts the turns to what the format expects (e.g. a fixed system header, or no system role at all).
        /// Called after the tools were described.
        /// </summary>
        public virtual List<PromptTurn> Prepare(List<PromptTurn> turns, PromptContext context) => turns;

        /// <summary>
        /// Appends one turn. An open-ended turn is the assistant's reply in progress: it is not closed so the model continues it.
        /// </summary>
        public abstract void AppendTurn(StringBuilder prompt, PromptTurn turn, bool openEnded);

        /// <summary>
        /// Appends the start of the assistant's reply.
        /// </summary>
        /// <param name="disableThinking">For models that can toggle reasoning: pre-fill an empty thinking block.</param>
        public abstract void AppendGenerationPrompt(StringBuilder prompt, bool disableThinking);

        /// <summary>The empty thinking block that tells a model which can toggle reasoning not to think.</summary>
        protected const string EmptyThinking = "<think>\n\n</think>\n\n";

        public override string ToString() => Name;
    }
}
