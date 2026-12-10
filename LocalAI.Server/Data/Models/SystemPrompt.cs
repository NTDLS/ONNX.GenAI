namespace LocalAI.Server.Data.Models
{
    /// <summary>
    /// A prompt that is used as the system message of a chat.
    /// </summary>
    public sealed class SystemPrompt
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
        public DateTime ModifiedUtc { get; set; }
    }
}
