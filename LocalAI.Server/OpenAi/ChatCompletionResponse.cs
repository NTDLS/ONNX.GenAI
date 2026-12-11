using LocalAI.Core.Chat;

namespace LocalAI.Server.OpenAi
{
    public sealed class ChatCompletionResponse
    {
        public string Id { get; set; } = string.Empty;
        public string Object { get; set; } = "chat.completion";
        public long Created { get; set; }
        public string Model { get; set; } = string.Empty;
        public string SystemFingerprint { get; set; } = "localai";
        public List<ChatChoice> Choices { get; set; } = [];
        public Usage? Usage { get; set; }
        /// <summary>Present when the conversation was compacted to fit the context window.</summary>
        public CompactionInfo? Compaction { get; set; }
        /// <summary>Timing information (extension).</summary>
        public Timings? Timings { get; set; }
    }
}
