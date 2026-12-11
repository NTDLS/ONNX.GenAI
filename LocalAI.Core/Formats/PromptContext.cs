namespace LocalAI.Core.Formats
{
    /// <summary>
    /// What a <see cref="ChatTemplate"/> may need to know about the request while it prepares the turns.
    /// </summary>
    /// <param name="ToolsOffered">Tools are described to the model.</param>
    /// <param name="DisableThinking">The model can toggle reasoning and should not think.</param>
    public sealed record PromptContext(bool ToolsOffered, bool DisableThinking);
}
