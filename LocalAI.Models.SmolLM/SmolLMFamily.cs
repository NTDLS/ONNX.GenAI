using LocalAI.Core.Formats;

namespace LocalAI.Models.SmolLM
{
    /// <summary>
    /// Hugging Face SmolLM: SmolLM3's own prompt format (switchable reasoning) and tool calls, and SmolLM2's tool calls.
    /// SmolLM and SmolLM2 use the shared ChatML prompt format.
    /// </summary>
    public sealed class SmolLMFamily : IModelFamily
    {
        public static readonly SmolLMFamily Instance = new();

        public string Name => "SmolLM";
        public IReadOnlyList<ChatTemplate> ChatTemplates { get; } = [SmolLM3Template.Instance, ChatMLTemplate.Instance];
        public IReadOnlyList<ToolSyntax> ToolSyntaxes { get; } = [SmolLM3ToolSyntax.Instance, SmolLM2ToolSyntax.Instance];
    }
}
