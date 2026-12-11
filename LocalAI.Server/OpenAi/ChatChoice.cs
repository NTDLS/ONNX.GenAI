using LocalAI.Core.Chat;
using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    public sealed class ChatChoice
    {
        public int Index { get; set; }
        public ChatMessage Message { get; set; } = new();
        public string? FinishReason { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public object? Logprobs { get; set; }
    }
}
