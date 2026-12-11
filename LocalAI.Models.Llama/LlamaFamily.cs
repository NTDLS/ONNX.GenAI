using LocalAI.Core.Formats;

namespace LocalAI.Models.Llama
{
    /// <summary>
    /// Llama 3.x (3.1, 3.2, 3.3): the Llama3 prompt format and tool calls.
    /// </summary>
    public sealed class LlamaFamily : IModelFamily
    {
        public static readonly LlamaFamily Instance = new();

        public string Name => "Llama";
        public IReadOnlyList<ChatTemplate> ChatTemplates { get; } = [Llama3Template.Instance];
        public IReadOnlyList<ToolSyntax> ToolSyntaxes { get; } = [Llama3ToolSyntax.Instance];
    }
}
