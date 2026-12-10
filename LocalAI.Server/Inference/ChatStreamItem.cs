using LocalAI.Server.OpenAi;

namespace LocalAI.Server.Inference
{
    /// <summary>
    /// What a chat request produces, in order: optionally a compaction, then text, then the final statistics.
    /// </summary>
    public abstract record ChatStreamItem;

    public sealed record CompactionItem(CompactionInfo Info) : ChatStreamItem;

    public sealed record TextItem(ChatTextEvent Event) : ChatStreamItem;

    public sealed record DoneItem(GenerationStats Stats) : ChatStreamItem;
}
