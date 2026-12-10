namespace LocalAI.Server.OpenAi
{
    public sealed class Usage
    {
        public int PromptTokens { get; set; }
        public int CompletionTokens { get; set; }
        public int TotalTokens { get; set; }
        public CompletionTokensDetails? CompletionTokensDetails { get; set; }
    }
}
