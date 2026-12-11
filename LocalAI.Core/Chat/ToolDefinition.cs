namespace LocalAI.Core.Chat
{
    public sealed class ToolDefinition
    {
        public string Type { get; set; } = "function";
        public FunctionDefinition Function { get; set; } = new();
    }
}
