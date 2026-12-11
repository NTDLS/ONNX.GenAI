namespace LocalAI.Core
{
    /// <summary>
    /// The prompt used to summarize (compact) the older part of a conversation.
    /// The instruction template supports the placeholders {transcript}, {previous_summary} and {max_words}.
    /// </summary>
    public sealed record CompactionInstructions(string SystemPrompt, string InstructionTemplate)
    {
        public static readonly CompactionInstructions Default = new(
            "You summarize chat transcripts so a conversation can continue with less context. You are faithful to the transcript and never invent details.",
            """
            Summarize the conversation below so that an assistant could continue it seamlessly.
            Keep: the user's goals and constraints, facts, decisions made, open questions and any instructions the user gave the assistant.
            Copy every name, number, code, date and identifier exactly as written; never replace them with a description such as "a code was given".
            Omit pleasantries and repetition. Write concise bullet points, at most {max_words} words in total. Output only the summary.

            {previous_summary}<transcript>
            {transcript}
            </transcript>
            """);
    }
}
