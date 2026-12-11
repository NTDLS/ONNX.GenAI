using LocalAI.Core.Chat;

namespace LocalAI.Server.OpenAi
{
    public sealed class ChatDelta
    {
        public string? Role { get; set; }
        public string? Content { get; set; }
        public string? ReasoningContent { get; set; }
        public List<ToolCall>? ToolCalls { get; set; }
    }
}
