namespace LocalAI.Server.Inference
{
    public sealed class GenerationStats
    {
        public int PromptTokens { get; set; }
        public int CompletionTokens { get; set; }
        public int ReasoningTokens { get; set; }
        public string FinishReason { get; set; } = "stop";
        public double PromptMs { get; set; }
        public double GenerationMs { get; set; }
        /// <summary>Set when constrained JSON decoding was requested but the runtime could not provide it.</summary>
        public bool GuidanceUnavailable { get; set; }

        public double TokensPerSecond => GenerationMs > 0 ? CompletionTokens / (GenerationMs / 1000.0) : 0;
    }
}
