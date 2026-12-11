using LocalAI.Core.Formats;

namespace LocalAI.Models.SmolLM
{
    /// <summary>
    /// Hugging Face SmolLM3: the SmolLM3 prompt format (switchable reasoning) and tool calls.
    /// </summary>
    public sealed class SmolLMFamily : IModelFamily
    {
        public static readonly SmolLMFamily Instance = new();

        public string Name => "SmolLM";
        public IReadOnlyList<ChatTemplate> ChatTemplates { get; } = [SmolLM3Template.Instance];
        public IReadOnlyList<ToolSyntax> ToolSyntaxes { get; } = [SmolLM3ToolSyntax.Instance];
    }
}
