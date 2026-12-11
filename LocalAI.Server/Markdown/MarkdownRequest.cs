namespace LocalAI.Server.Markdown
{
    /// <summary>
    /// POST /api/markdown: texts to render; the response has the HTML of each, in the same order.
    /// </summary>
    public sealed class MarkdownRequest
    {
        public List<string?> Texts { get; set; } = [];
    }
}
