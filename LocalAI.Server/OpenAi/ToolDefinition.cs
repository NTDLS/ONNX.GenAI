namespace LocalAI.Server.OpenAi
{
    public sealed class ToolDefinition
    {
        public string Type { get; set; } = "function";
        public FunctionDefinition Function { get; set; } = new();
    }
}
