namespace LocalAI.Server.Data.Models
{
    /// <summary>
    /// A prompt that is used to summarize (compact) the older part of a conversation.
    /// The instruction template supports the placeholders {transcript}, {previous_summary} and {max_words}.
    /// </summary>
    public sealed class CompactionPrompt
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string SystemPrompt { get; set; } = string.Empty;
        public string InstructionTemplate { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
        public DateTime ModifiedUtc { get; set; }
    }
}
