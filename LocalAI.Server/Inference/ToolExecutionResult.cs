namespace LocalAI.Server.Inference
{
    /// <summary>
    /// The result of running a built-in tool. The text is what is sent back to the model as the tool message.
    /// </summary>
    public sealed record ToolExecutionResult(string Name, string Content, bool IsError);
}
