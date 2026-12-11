namespace LocalAI.Core.Formats
{
    /// <summary>
    /// A model family library: the prompt formats and tool syntaxes its models were trained with.
    /// </summary>
    public interface IModelFamily
    {
        string Name { get; }
        IReadOnlyList<ChatTemplate> ChatTemplates { get; }
        IReadOnlyList<ToolSyntax> ToolSyntaxes { get; }
    }
}
