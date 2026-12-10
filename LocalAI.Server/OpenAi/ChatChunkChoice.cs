using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    public sealed class ChatChunkChoice
    {
        public int Index { get; set; }
        public ChatDelta Delta { get; set; } = new();

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? FinishReason { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public object? Logprobs { get; set; }
    }
}
