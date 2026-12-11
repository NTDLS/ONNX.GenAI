using LocalAI.Core.Formats;

namespace LocalAI.Models.Qwen
{
    /// <summary>
    /// Qwen2.5 and Qwen3: the ChatML prompt format and Hermes tool calls (both shared formats from LocalAI.Core).
    /// </summary>
    public sealed class QwenFamily : IModelFamily
    {
        public static readonly QwenFamily Instance = new();

        public string Name => "Qwen";
        public IReadOnlyList<ChatTemplate> ChatTemplates { get; } = [ChatMLTemplate.Instance];
        public IReadOnlyList<ToolSyntax> ToolSyntaxes { get; } = [HermesToolSyntax.Instance];
    }
}
