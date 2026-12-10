namespace LocalAI.Server.Data.Models
{
    /// <summary>
    /// A model that is served by the API, with its default generation settings.
    /// </summary>
    public sealed class ModelProfile
    {
        /// <summary>The model id used in the API (the "model" field of a request).</summary>
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        /// <summary>The folder the model was downloaded to.</summary>
        public string Path { get; set; } = string.Empty;
        /// <summary>
        /// Optional: a sub folder that holds a genai_config.json, or a relative path to an .onnx file.
        /// When empty the best CPU variant is found automatically.
        /// </summary>
        public string? Variant { get; set; }
        public ChatFormat ChatFormat { get; set; }
        public ReasoningMode ReasoningMode { get; set; }
        public ToolFormat ToolFormat { get; set; }
        /// <summary>The context window (prompt + completion tokens) that is allowed.</summary>
        public int ContextLength { get; set; }
        public int DefaultMaxTokens { get; set; }
        public double Temperature { get; set; }
        public double TopP { get; set; }
        public int TopK { get; set; }
        public double RepetitionPenalty { get; set; }
        public int? SystemPromptId { get; set; }
        public int? CompactionPromptId { get; set; }
        public bool IsEnabled { get; set; }
        public int SortOrder { get; set; }
    }
}
