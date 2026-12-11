using LocalAI.Core.Chat;

namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// POST /v1/context/compact and /v1/context/tokens
    /// </summary>
    public sealed class ContextRequest
    {
        public string Model { get; set; } = string.Empty;
        public List<ChatMessage> Messages { get; set; } = [];
        public int? SystemPromptId { get; set; }
        public int? MaxTokens { get; set; }
        public CompactionOptions? Compaction { get; set; }
    }
}
