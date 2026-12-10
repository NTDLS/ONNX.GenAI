using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// The JSON options used for every API request and response (snake_case, nulls omitted).
    /// </summary>
    public static class ApiJson
    {
        public static readonly JsonSerializerOptions Options = Configure(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        public static JsonSerializerOptions Configure(JsonSerializerOptions options)
        {
            options.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            options.PropertyNameCaseInsensitive = true;
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }
    }

    #region Requests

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

    public sealed class ToolDefinition
    {
        public string Type { get; set; } = "function";
        public FunctionDefinition Function { get; set; } = new();
    }

    public sealed class FunctionDefinition
    {
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public JsonElement? Parameters { get; set; }
        public bool? Strict { get; set; }
    }

    public sealed class ToolCall
    {
        /// <summary>Only used in streamed deltas.</summary>
        public int? Index { get; set; }
        public string Id { get; set; } = string.Empty;
        public string Type { get; set; } = "function";
        public FunctionCall Function { get; set; } = new();
    }

    public sealed class FunctionCall
    {
        public string Name { get; set; } = string.Empty;
        /// <summary>The arguments, as a JSON string.</summary>
        public string Arguments { get; set; } = "{}";
    }

    public sealed class ResponseFormat
    {
        /// <summary>text, json_object or json_schema.</summary>
        public string Type { get; set; } = "text";
        public JsonSchemaFormat? JsonSchema { get; set; }
    }

    public sealed class JsonSchemaFormat
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public JsonElement? Schema { get; set; }
        public bool? Strict { get; set; }
    }

    public sealed class StreamOptions
    {
        public bool IncludeUsage { get; set; }
    }

    /// <summary>
    /// Settings for automatic context compaction (an extension to the OpenAI API).
    /// </summary>
    public sealed class CompactionOptions
    {
        /// <summary>Compact automatically when the prompt grows past the threshold. Default true.</summary>
        public bool? Enabled { get; set; }
        /// <summary>The fraction of the context window that triggers compaction (0.1 - 1.0). Default 0.75.</summary>
        public double? Threshold { get; set; }
        /// <summary>How many of the most recent messages are kept word for word. Default 4.</summary>
        public int? KeepRecent { get; set; }
        /// <summary>The compaction prompt to use (defaults to the model's).</summary>
        public int? PromptId { get; set; }
        /// <summary>The maximum length of the summary, in tokens. Default 512.</summary>
        public int? MaxSummaryTokens { get; set; }
    }

    public sealed class ChatTemplateKwargs
    {
        public bool? EnableThinking { get; set; }
    }

    public sealed class ReasoningOptions
    {
        public string? Effort { get; set; }
    }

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

    /// <summary>
    /// POST /v1/context/compact and /v1/context/tokens
    /// </summary>
    public sealed class ContextRequest
    {
        public string Model { get; set; } = string.Empty;
        public List<ChatMessage> Messages { get; set; } = [];
        public int? SystemPromptId { get; set; }
        public int? MaxTokens { get; set; }
        public CompactionOptions? Compaction { get; set; }
    }

    #endregion

    #region Responses

    public sealed class Usage
    {
        public int PromptTokens { get; set; }
        public int CompletionTokens { get; set; }
        public int TotalTokens { get; set; }
        public CompletionTokensDetails? CompletionTokensDetails { get; set; }
    }

    public sealed class CompletionTokensDetails
    {
        public int ReasoningTokens { get; set; }
    }

    public sealed class ChatChoice
    {
        public int Index { get; set; }
        public ChatMessage Message { get; set; } = new();
        public string? FinishReason { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public object? Logprobs { get; set; }
    }

    public sealed class ChatCompletionResponse
    {
        public string Id { get; set; } = string.Empty;
        public string Object { get; set; } = "chat.completion";
        public long Created { get; set; }
        public string Model { get; set; } = string.Empty;
        public string SystemFingerprint { get; set; } = "localai";
        public List<ChatChoice> Choices { get; set; } = [];
        public Usage? Usage { get; set; }
        /// <summary>Present when the conversation was compacted to fit the context window.</summary>
        public CompactionInfo? Compaction { get; set; }
        /// <summary>Timing information (extension).</summary>
        public Timings? Timings { get; set; }
    }

    public sealed class ChatDelta
    {
        public string? Role { get; set; }
        public string? Content { get; set; }
        public string? ReasoningContent { get; set; }
        public List<ToolCall>? ToolCalls { get; set; }
    }

    public sealed class ChatChunkChoice
    {
        public int Index { get; set; }
        public ChatDelta Delta { get; set; } = new();

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? FinishReason { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public object? Logprobs { get; set; }
    }

    public sealed class ChatCompletionChunk
    {
        public string Id { get; set; } = string.Empty;
        public string Object { get; set; } = "chat.completion.chunk";
        public long Created { get; set; }
        public string Model { get; set; } = string.Empty;
        public string SystemFingerprint { get; set; } = "localai";
        public List<ChatChunkChoice> Choices { get; set; } = [];

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public Usage? Usage { get; set; }

        public CompactionInfo? Compaction { get; set; }
        public Timings? Timings { get; set; }
    }

    public sealed class Timings
    {
        public double PromptMs { get; set; }
        public double GenerationMs { get; set; }
        public double TokensPerSecond { get; set; }
    }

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

    public sealed class ModelInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Object { get; set; } = "model";
        public long Created { get; set; }
        public string OwnedBy { get; set; } = "local";
        //Extensions.
        public string? DisplayName { get; set; }
        public int ContextLength { get; set; }
        public int DefaultMaxTokens { get; set; }
        public string Reasoning { get; set; } = "none";
        public bool SupportsJson { get; set; } = true;
        public bool SupportsTools { get; set; }
        public bool Available { get; set; }
        public bool Loaded { get; set; }
        public string? Status { get; set; }
        public ModelDefaults? Defaults { get; set; }
    }

    public sealed class ModelDefaults
    {
        public double Temperature { get; set; }
        public double TopP { get; set; }
        public int TopK { get; set; }
        public double RepetitionPenalty { get; set; }
        public int? SystemPromptId { get; set; }
        public int? CompactionPromptId { get; set; }
    }

    public sealed class ModelList
    {
        public string Object { get; set; } = "list";
        public List<ModelInfo> Data { get; set; } = [];
    }

    public sealed class ErrorResponse
    {
        public ErrorBody Error { get; set; } = new();

        public ErrorResponse() { }

        public ErrorResponse(string message, string type = "invalid_request_error", string? code = null, string? param = null)
        {
            Error = new ErrorBody { Message = message, Type = type, Code = code, Param = param };
        }
    }

    public sealed class ErrorBody
    {
        public string Message { get; set; } = string.Empty;
        public string Type { get; set; } = "invalid_request_error";

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? Param { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? Code { get; set; }
    }

    #endregion

    #region Converters

    /// <summary>
    /// Reads message content that is either a string or an array of content parts; writes a string.
    /// </summary>
    public sealed class MessageContentConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null:
                    return null;
                case JsonTokenType.String:
                    return reader.GetString();
                case JsonTokenType.StartArray:
                    {
                        using var document = JsonDocument.ParseValue(ref reader);
                        var text = new StringBuilder();
                        foreach (var part in document.RootElement.EnumerateArray())
                        {
                            if (part.ValueKind == JsonValueKind.String)
                            {
                                text.Append(part.GetString());
                            }
                            else if (part.ValueKind == JsonValueKind.Object
                                && part.TryGetProperty("text", out var partText) && partText.ValueKind == JsonValueKind.String)
                            {
                                text.Append(partText.GetString());
                            }
                            else if (part.ValueKind == JsonValueKind.Object && part.TryGetProperty("type", out var type)
                                && type.GetString() is string kind && kind != "text")
                            {
                                throw new JsonException($"Content parts of type '{kind}' are not supported by these models.");
                            }
                        }
                        return text.ToString();
                    }
                default:
                    throw new JsonException("Message content must be a string or an array of content parts.");
            }
        }

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
        {
            if (value == null) writer.WriteNullValue();
            else writer.WriteStringValue(value);
        }
    }

    /// <summary>
    /// "stop" may be a string or an array of strings.
    /// </summary>
    public sealed class StopConverter : JsonConverter<List<string>?>
    {
        public override List<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null:
                    return null;
                case JsonTokenType.String:
                    return [reader.GetString()!];
                case JsonTokenType.StartArray:
                    {
                        var list = new List<string>();
                        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                        {
                            if (reader.TokenType == JsonTokenType.String && reader.GetString() is string s && s.Length > 0)
                            {
                                list.Add(s);
                            }
                        }
                        return list;
                    }
                default:
                    throw new JsonException("stop must be a string or an array of strings.");
            }
        }

        public override void Write(Utf8JsonWriter writer, List<string>? value, JsonSerializerOptions options)
            => JsonSerializer.Serialize(writer, value, options);
    }

    #endregion
}
