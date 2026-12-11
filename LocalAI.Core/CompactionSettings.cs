namespace LocalAI.Core
{
    /// <summary>
    /// How a conversation is kept inside the context window: when it grows past the threshold, the older messages
    /// are replaced with a summary written by the model.
    /// </summary>
    public sealed class CompactionSettings
    {
        /// <summary>Compact automatically when the prompt grows past the threshold.</summary>
        public bool Enabled { get; set; } = true;
        /// <summary>The fraction of the context window that triggers compaction (0.1 - 1.0).</summary>
        public double Threshold { get; set; } = 0.75;
        /// <summary>How many of the most recent messages are kept word for word.</summary>
        public int KeepRecent { get; set; } = 4;
        /// <summary>The maximum length of the summary, in tokens.</summary>
        public int MaxSummaryTokens { get; set; } = 512;
        public CompactionInstructions Instructions { get; set; } = CompactionInstructions.Default;
    }
}
