using LocalAI.Core.Formats;

namespace LocalAI.Models.Gemma
{
    /// <summary>
    /// Gemma 2 and 3: the Gemma prompt format. The small Gemma models were not trained to call tools.
    /// </summary>
    public sealed class GemmaFamily : IModelFamily
    {
        public static readonly GemmaFamily Instance = new();

        public string Name => "Gemma";
        public IReadOnlyList<ChatTemplate> ChatTemplates { get; } = [GemmaTemplate.Instance];
        public IReadOnlyList<ToolSyntax> ToolSyntaxes { get; } = [];
    }
}
