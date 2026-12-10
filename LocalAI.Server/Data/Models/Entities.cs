namespace LocalAI.Server.Data.Models
{
    /// <summary>
    /// A prompt that is used as the system message of a chat.
    /// </summary>
    public sealed class SystemPrompt
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
        public DateTime ModifiedUtc { get; set; }
    }

    /// <summary>
    /// A prompt that is used to summarize (compact) the older part of a conversation.
    /// The instruction template supports the placeholders {transcript}, {previous_summary} and {max_words}.
    /// </summary>
    public sealed class CompactionPrompt
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string SystemPrompt { get; set; } = string.Empty;
        public string InstructionTemplate { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
        public DateTime ModifiedUtc { get; set; }
    }

    /// <summary>
    /// How a model's reasoning ("thinking") output is controlled.
    /// </summary>
    public enum ReasoningMode
    {
        /// <summary>The model does not produce reasoning.</summary>
        None,
        /// <summary>The model can think or not, per request (e.g. Qwen3).</summary>
        Toggle,
        /// <summary>The model always reasons before answering (e.g. Phi-4-mini-reasoning).</summary>
        Always
    }

    /// <summary>
    /// The prompt format that a model was trained with.
    /// </summary>
    public enum ChatFormat
    {
        /// <summary>&lt;|im_start|&gt;role ... &lt;|im_end|&gt; (Qwen).</summary>
        ChatML,
        /// <summary>&lt;|user|&gt;\n ... &lt;|end|&gt;\n (Phi-3).</summary>
        Phi3,
        /// <summary>&lt;|user|&gt; ... &lt;|end|&gt; without new lines (Phi-4).</summary>
        Phi4
    }

    /// <summary>
    /// How a model was trained to call tools (functions).
    /// </summary>
    public enum ToolFormat
    {
        /// <summary>The model was not trained to call tools.</summary>
        None,
        /// <summary>Tools in a &lt;tools&gt; block of the system prompt, calls in &lt;tool_call&gt; tags (Qwen2.5, Qwen3).</summary>
        Hermes,
        /// <summary>Tools in &lt;|tool|&gt; of the system prompt, calls in &lt;|tool_call|&gt; tags (Phi-4-mini).</summary>
        Phi4
    }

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

    /// <summary>
    /// A server-wide setting.
    /// </summary>
    public sealed class Setting
    {
        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }
}
