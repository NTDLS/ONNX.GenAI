namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// Settings for automatic context compaction (an extension to the OpenAI API).
    /// </summary>
    public sealed class CompactionOptions
    {
        /// <summary>Compact automatically when the prompt grows past the threshold. Default true.</summary>
        public bool? Enabled { get; set; }
        /// <summary>The fraction of the context window that triggers compaction (0.1 - 1.0). Default 0.75.</summary>
        public double? Threshold { get; set; }
        /// <summary>How many of the most recent messages are kept word for word. Default 4.</summary>
        public int? KeepRecent { get; set; }
        /// <summary>The compaction prompt to use (defaults to the model's).</summary>
        public int? PromptId { get; set; }
        /// <summary>The maximum length of the summary, in tokens. Default 512.</summary>
        public int? MaxSummaryTokens { get; set; }
    }
}
