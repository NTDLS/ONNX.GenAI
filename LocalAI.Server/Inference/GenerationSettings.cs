namespace LocalAI.Server.Inference
{
    public sealed class GenerationSettings
    {
        public int MaxTokens { get; set; } = 512;
        public double Temperature { get; set; } = 0.7;
        public double TopP { get; set; } = 0.9;
        public int TopK { get; set; } = 40;
        public double RepetitionPenalty { get; set; } = 1.0;
        public int? Seed { get; set; }
        /// <summary>When set, output is constrained to JSON that matches this schema.</summary>
        public string? JsonSchema { get; set; }
        /// <summary>Whether the output starts with a &lt;think&gt; block that should be split out.</summary>
        public bool ParseReasoning { get; set; }
        public List<string> StopSequences { get; set; } = [];
        /// <summary>When set, tool calls are parsed out of the content.</summary>
        public ToolPlan? Tools { get; set; }
    }
}
