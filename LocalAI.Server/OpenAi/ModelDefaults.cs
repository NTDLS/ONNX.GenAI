namespace LocalAI.Server.OpenAi
{
    public sealed class ModelDefaults
    {
        public double Temperature { get; set; }
        public double TopP { get; set; }
        public int TopK { get; set; }
        public double RepetitionPenalty { get; set; }
        public int? SystemPromptId { get; set; }
        public int? CompactionPromptId { get; set; }
    }
}
