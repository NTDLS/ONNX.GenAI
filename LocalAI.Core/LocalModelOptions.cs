using Microsoft.Extensions.Logging;

namespace LocalAI.Core
{
    public sealed class LocalModelOptions
    {
        /// <summary>
        /// Where configs are generated for models exported for transformers.js (which ship without a genai_config.json).
        /// The model's own folder is never changed.
        /// </summary>
        public string PreparedDirectory { get; set; } = Path.Combine(Path.GetTempPath(), "LocalAI", "Prepared");

        /// <summary>CPU threads; 0 lets ONNX Runtime decide (one per physical core).</summary>
        public int IntraOpThreads { get; set; }

        public ILoggerFactory? LoggerFactory { get; set; }
    }
}
