using LocalAI.Core.Chat;

namespace LocalAI.Core
{
    /// <summary>
    /// A chat completion request. Settings left null use the model's defaults.
    /// </summary>
    public sealed class ChatOptions
    {
        public IReadOnlyList<ChatMessage> Messages { get; set; } = [];

        public int? MaxTokens { get; set; }
        public double? Temperature { get; set; }
        public double? TopP { get; set; }
        public int? TopK { get; set; }
        public double? RepetitionPenalty { get; set; }
        public int? Seed { get; set; }

        /// <summary>Generation stops when the content contains one of these (it is not included).</summary>
        public IReadOnlyList<string> StopSequences { get; set; } = [];

        /// <summary>For models that can toggle reasoning: whether to think before answering (default true).</summary>
        public bool? Thinking { get; set; }

        public JsonMode JsonMode { get; set; }
        /// <summary>The JSON schema the output must match, for <see cref="JsonMode.Schema"/>.</summary>
        public string? JsonSchema { get; set; }

        /// <summary>Tools the model may call. JSON mode does not apply when tools are offered.</summary>
        public IReadOnlyList<ToolDefinition> Tools { get; set; } = [];
        public ToolChoice ToolChoice { get; set; } = ToolChoice.Auto;

        public CompactionSettings Compaction { get; set; } = new();
    }
}
