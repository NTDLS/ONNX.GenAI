using LocalAI.Core.Chat;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// POST /v1/chat/completions
    /// </summary>
    public sealed class ChatCompletionRequest
    {
        public string Model { get; set; } = string.Empty;
        public List<ChatMessage> Messages { get; set; } = [];
        public bool Stream { get; set; }
        public StreamOptions? StreamOptions { get; set; }
        public double? Temperature { get; set; }
        public double? TopP { get; set; }
        public int? MaxTokens { get; set; }
        public int? MaxCompletionTokens { get; set; }
        public int? Seed { get; set; }
        public int? N { get; set; }

        [JsonConverter(typeof(StopConverter))]
        public List<string>? Stop { get; set; }

        public ResponseFormat? ResponseFormat { get; set; }

        public List<ToolDefinition>? Tools { get; set; }
        /// <summary>"none", "auto", "required" or {"type":"function","function":{"name":"..."}}.</summary>
        public JsonElement? ToolChoice { get; set; }
        public bool? ParallelToolCalls { get; set; }

        /// <summary>none/minimal disable thinking on models that can toggle it; low/medium/high enable it.</summary>
        public string? ReasoningEffort { get; set; }
        public ReasoningOptions? Reasoning { get; set; }

        //Extensions commonly accepted by OpenAI compatible servers.
        public int? TopK { get; set; }
        public double? RepetitionPenalty { get; set; }
        public bool? EnableThinking { get; set; }
        public ChatTemplateKwargs? ChatTemplateKwargs { get; set; }

        //Extensions specific to this server.
        /// <summary>Prepends this stored system prompt when the request has no system message.</summary>
        public int? SystemPromptId { get; set; }
        public CompactionOptions? Compaction { get; set; }
        /// <summary>Adds the server's built-in file tools (read_file, write_file, list_files, find_files, grep) to "tools".</summary>
        public bool? BuiltinTools { get; set; }

        //Accepted for compatibility, not used.
        public double? PresencePenalty { get; set; }
        public double? FrequencyPenalty { get; set; }
        public string? User { get; set; }

        public int? EffectiveMaxTokens => MaxCompletionTokens ?? MaxTokens;

        /// <summary>
        /// Whether the caller asked for thinking to be on or off; null when they did not say.
        /// </summary>
        public bool? RequestedThinking()
        {
            if (EnableThinking.HasValue) return EnableThinking;
            if (ChatTemplateKwargs?.EnableThinking.HasValue == true) return ChatTemplateKwargs.EnableThinking;
            var effort = ReasoningEffort ?? Reasoning?.Effort;
            if (string.IsNullOrWhiteSpace(effort)) return null;
            return !(effort.Equals("none", StringComparison.OrdinalIgnoreCase) || effort.Equals("minimal", StringComparison.OrdinalIgnoreCase));
        }
    }
}
