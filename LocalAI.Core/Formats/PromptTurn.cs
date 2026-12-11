namespace LocalAI.Core.Formats
{
    /// <summary>
    /// One turn of a prompt, after the chat messages were normalized (roles are those the template renders).
    /// </summary>
    public sealed record PromptTurn(string Role, string Content);
}
