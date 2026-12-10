namespace LocalAI.Server.Inference
{
    public sealed class ContextLengthExceededException(int promptTokens, int contextLength)
        : Exception($"The prompt is {promptTokens} tokens, which does not fit the model's context window of {contextLength} tokens.")
    {
        public int PromptTokens { get; } = promptTokens;
        public int ContextLength { get; } = contextLength;
    }
}
