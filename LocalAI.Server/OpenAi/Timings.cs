namespace LocalAI.Server.OpenAi
{
    public sealed class Timings
    {
        public double PromptMs { get; set; }
        public double GenerationMs { get; set; }
        public double TokensPerSecond { get; set; }
    }
}
