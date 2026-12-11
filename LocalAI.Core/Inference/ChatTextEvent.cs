using LocalAI.Core.Chat;

namespace LocalAI.Core.Inference
{
    public readonly record struct ChatTextEvent(ChatEventKind Kind, string Text, ToolCall? Call = null);
}
