using LocalAI.Core.Chat;
using LocalAI.Core.Inference;

namespace LocalAI.Core
{
    /// <summary>
    /// A finished chat completion.
    /// </summary>
    public sealed class ChatResult
    {
        public string Content { get; init; } = string.Empty;
        public string Reasoning { get; init; } = string.Empty;
        public IReadOnlyList<ToolCall> ToolCalls { get; init; } = [];
        public GenerationStats Stats { get; init; } = new();
        /// <summary>Set when the conversation was compacted; replace the history with its messages.</summary>
        public CompactionInfo? Compaction { get; init; }

        /// <summary>"stop", "length" or "tool_calls".</summary>
        public string FinishReason => Stats.FinishReason;

        /// <summary>The reply as an assistant message, to add to the conversation.</summary>
        public ChatMessage ToMessage() => new("assistant", Content)
        {
            ToolCalls = ToolCalls.Count > 0 ? [.. ToolCalls] : null
        };
    }
}
