namespace LocalAI.Server.OpenAi
{
    public sealed class ToolCall
    {
        /// <summary>Only used in streamed deltas.</summary>
        public int? Index { get; set; }
        public string Id { get; set; } = string.Empty;
        public string Type { get; set; } = "function";
        public FunctionCall Function { get; set; } = new();
    }
}
