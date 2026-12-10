using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// A chat message. "content" may be a string or an array of content parts ([{ "type": "text", "text": "..." }]).
    /// </summary>
    public sealed class ChatMessage
    {
        public string Role { get; set; } = "user";

        [JsonConverter(typeof(MessageContentConverter))]
        public string? Content { get; set; }

        /// <summary>The reasoning of an assistant message (ignored on input, never sent back to the model).</summary>
        public string? ReasoningContent { get; set; }

        public string? Name { get; set; }

        /// <summary>The tool calls an assistant message made.</summary>
        public List<ToolCall>? ToolCalls { get; set; }

        /// <summary>For role "tool": the id of the call this message answers.</summary>
        public string? ToolCallId { get; set; }

        public ChatMessage() { }

        public ChatMessage(string role, string? content)
        {
            Role = role;
            Content = content;
        }
    }
}
