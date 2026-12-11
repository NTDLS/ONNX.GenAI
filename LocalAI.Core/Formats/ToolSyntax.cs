using LocalAI.Core.Chat;

namespace LocalAI.Core.Formats
{
    /// <summary>
    /// How a model family was trained to call tools (functions): how the tools are described to it, how its calls
    /// are written and how results are given back. Model family libraries derive from this class.
    /// </summary>
    public abstract class ToolSyntax
    {
        /// <summary>The name the syntax is registered and stored under (e.g. "Hermes").</summary>
        public abstract string Name { get; }

        /// <summary>The tag before a call.</summary>
        public abstract string StartTag { get; }

        /// <summary>The tag after a call.</summary>
        public abstract string EndTag { get; }

        /// <summary>The text that describes the tools to the model.</summary>
        public abstract string DescribeTools(IReadOnlyList<ToolDefinition> tools);

        /// <summary>
        /// Places the tool description in the prompt. By default it is added to the end of the system prompt.
        /// </summary>
        public virtual void AddDescription(List<PromptTurn> turns, string description)
            => AddToSystem(turns, description, "\n\n");

        /// <summary>How an assistant message's earlier tool calls are shown to the model.</summary>
        public abstract string RenderCalls(IReadOnlyList<ToolCall> calls);

        /// <summary>What separates an assistant message's text from the calls that follow it.</summary>
        public virtual string CallSeparator => "\n";

        /// <summary>Adds a tool result (a "tool" message) to the turns.</summary>
        public abstract void AddResult(List<PromptTurn> turns, ChatMessage message);

        /// <summary>
        /// Text placed at the start of the assistant's reply so the model has to write a call; null when the call is optional.
        /// </summary>
        /// <param name="required">The model must call a tool.</param>
        /// <param name="forcedName">The model must call this tool.</param>
        public virtual string? Prefill(bool required, string? forcedName)
        {
            if (forcedName != null) return $"{StartTag}\n{{\"name\": {ToolJson.Quote(forcedName)}, \"arguments\": ";
            if (required) return $"{StartTag}\n";
            return null;
        }

        /// <summary>
        /// Adds text to the end of the leading system turn, or inserts a system turn when there is none.
        /// </summary>
        protected static void AddToSystem(List<PromptTurn> turns, string text, string joiner)
        {
            if (turns.Count > 0 && turns[0].Role == "system")
            {
                turns[0] = turns[0] with { Content = turns[0].Content + joiner + text };
            }
            else
            {
                turns.Insert(0, new PromptTurn("system", text));
            }
        }

        public override string ToString() => Name;
    }
}
