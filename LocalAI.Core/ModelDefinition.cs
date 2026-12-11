using LocalAI.Core.Formats;

namespace LocalAI.Core
{
    /// <summary>
    /// A model on disk and how to talk to it: its prompt format, tool syntax and default generation settings.
    /// </summary>
    public sealed class ModelDefinition
    {
        /// <summary>A name for the model (used in logs and as the prepared folder's name).</summary>
        public string Id { get; set; } = "model";

        /// <summary>The folder the model was downloaded to.</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// Optional: a sub folder that holds a genai_config.json, or a relative path to an .onnx file.
        /// When empty the best CPU variant is found automatically.
        /// </summary>
        public string? Variant { get; set; }

        /// <summary>The prompt format the model was trained with (from a model family library).</summary>
        public required ChatTemplate ChatTemplate { get; set; }

        /// <summary>How the model calls tools; null when it was not trained to.</summary>
        public ToolSyntax? ToolSyntax { get; set; }

        public ReasoningMode ReasoningMode { get; set; }

        /// <summary>The context window (prompt + completion tokens) that is allowed.</summary>
        public int ContextLength { get; set; } = 4096;
        public int DefaultMaxTokens { get; set; } = 1024;
        public double Temperature { get; set; } = 0.7;
        public double TopP { get; set; } = 0.9;
        public int TopK { get; set; } = 40;
        public double RepetitionPenalty { get; set; } = 1.0;
    }
}
