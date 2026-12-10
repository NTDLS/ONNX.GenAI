using LocalAI.Server.OpenAi;

namespace LocalAI.Server.Inference
{
    public readonly record struct ChatTextEvent(ChatEventKind Kind, string Text, ToolCall? Call = null);
}
