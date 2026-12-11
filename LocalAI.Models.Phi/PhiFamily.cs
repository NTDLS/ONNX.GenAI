using LocalAI.Core.Formats;

namespace LocalAI.Models.Phi
{
    /// <summary>
    /// Phi-3 and Phi-4-mini: the Phi3 and Phi4 prompt formats and Phi-4-mini's tool calls.
    /// </summary>
    public sealed class PhiFamily : IModelFamily
    {
        public static readonly PhiFamily Instance = new();

        public string Name => "Phi";
        public IReadOnlyList<ChatTemplate> ChatTemplates { get; } = [Phi3Template.Instance, Phi4Template.Instance];
        public IReadOnlyList<ToolSyntax> ToolSyntaxes { get; } = [Phi4ToolSyntax.Instance];
    }
}
