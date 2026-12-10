namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// Describes a compaction. Clients should replace their history with <see cref="Messages"/>.
    /// </summary>
    public sealed class CompactionInfo
    {
        public bool Applied { get; set; }
        public int SummarizedMessages { get; set; }
        public int TokensBefore { get; set; }
        public int TokensAfter { get; set; }
        public string? Summary { get; set; }
        public string? Note { get; set; }
        public List<ChatMessage> Messages { get; set; } = [];
    }
}
