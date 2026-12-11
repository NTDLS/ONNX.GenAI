using LocalAI.Core.Chat;
using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    public sealed class ChatCompletionChunk
    {
        public string Id { get; set; } = string.Empty;
        public string Object { get; set; } = "chat.completion.chunk";
        public long Created { get; set; }
        public string Model { get; set; } = string.Empty;
        public string SystemFingerprint { get; set; } = "localai";
        public List<ChatChunkChoice> Choices { get; set; } = [];

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public Usage? Usage { get; set; }

        public CompactionInfo? Compaction { get; set; }
        public Timings? Timings { get; set; }
    }
}
