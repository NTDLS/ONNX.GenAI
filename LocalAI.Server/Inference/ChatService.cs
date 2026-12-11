using LocalAI.Core;
using LocalAI.Core.Chat;
using LocalAI.Core.Inference;
using LocalAI.Core.Tools;
using LocalAI.Server.Data.Models;
using LocalAI.Server.Data.Repositories;
using LocalAI.Server.OpenAi;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace LocalAI.Server.Inference
{
    /// <summary>
    /// Runs the API's chat requests: validates them, applies what is stored in the database (system prompts,
    /// compaction prompts, built-in tools) and hands them to the library's <see cref="ChatRunner"/>.
    /// </summary>
    public sealed class ChatService(ModelManager models, ChatRunner runner, SystemPromptRepository systemPrompts,
        CompactionPromptRepository compactionPrompts, BuiltInTools builtInTools)
    {
        /// <summary>
        /// Runs a chat completion, streaming what it produces.
        /// </summary>
        public async IAsyncEnumerable<ChatStreamItem> RunAsync(ChatCompletionRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Validate(request);

            using var lease = await models.AcquireAsync(request.Model, cancellationToken);
            var options = ToOptions(lease, request);

            await foreach (var item in runner.RunAsync(lease.Model, options, cancellationToken))
            {
                yield return item;
            }
        }

        private static void Validate(ChatCompletionRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Model)) throw new BadRequestException("'model' is required.", "model");
            if (request.Messages == null || request.Messages.Count == 0) throw new BadRequestException("'messages' must contain at least one message.", "messages");
            if (request.N is > 1) throw new BadRequestException("Only n = 1 is supported.", "n");
            if (request.EffectiveMaxTokens is < 1) throw new BadRequestException("'max_tokens' must be at least 1.", "max_tokens");
            if (request.Temperature is < 0 or > 2) throw new BadRequestException("'temperature' must be between 0 and 2.", "temperature");
            if (request.TopP is <= 0 or > 1) throw new BadRequestException("'top_p' must be greater than 0 and at most 1.", "top_p");
            var type = request.ResponseFormat?.Type ?? "text";
            if (type is not ("text" or "json_object" or "json_schema"))
                throw new BadRequestException("'response_format.type' must be text, json_object or json_schema.", "response_format");
            if (type == "json_schema" && request.ResponseFormat?.JsonSchema?.Schema == null)
                throw new BadRequestException("'response_format.json_schema.schema' is required for json_schema.", "response_format");
        }

        private ChatOptions ToOptions(ModelLease lease, ChatCompletionRequest request)
        {
            var definition = lease.Model.Definition;
            var tools = request.Tools ?? [];
            if (request.BuiltinTools == true)
            {
                tools = [.. tools, .. builtInTools.Definitions.Where(o => !tools.Any(t => t.Function.Name == o.Function.Name))];
            }
            var toolChoice = ParseToolChoice(request.ToolChoice, tools);
            if (toolChoice.Mode != ToolChoiceMode.None && tools.Any(IsFunction) && definition.ToolSyntax == null)
            {
                throw new BadRequestException($"The model '{definition.Id}' was not trained to call tools.", "tools");
            }

            return new ChatOptions
            {
                Messages = PrepareMessages(lease.Profile, request.Messages, request.SystemPromptId),
                MaxTokens = request.EffectiveMaxTokens,
                Temperature = request.Temperature,
                TopP = request.TopP,
                TopK = request.TopK,
                RepetitionPenalty = request.RepetitionPenalty,
                Seed = request.Seed,
                StopSequences = request.Stop ?? [],
                Thinking = request.RequestedThinking(),
                JsonMode = request.ResponseFormat?.Type switch
                {
                    "json_object" => JsonMode.Object,
                    "json_schema" => JsonMode.Schema,
                    _ => JsonMode.None
                },
                JsonSchema = request.ResponseFormat?.Type == "json_schema" ? request.ResponseFormat.JsonSchema!.Schema!.Value.GetRawText() : null,
                Tools = tools,
                ToolChoice = toolChoice,
                Compaction = ToCompactionSettings(lease.Profile, request.Compaction)
            };
        }

        private static bool IsFunction(ToolDefinition tool) => tool.Type == "function" && !string.IsNullOrWhiteSpace(tool.Function?.Name);

        /// <summary>
        /// "none", "auto", "required" or {"type": "function", "function": {"name": "..."}}.
        /// </summary>
        private static ToolChoice ParseToolChoice(JsonElement? choice, IReadOnlyList<ToolDefinition> tools)
        {
            if (choice is not JsonElement value) return ToolChoice.Auto;

            if (value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() switch
                {
                    "auto" or null => ToolChoice.Auto,
                    "none" => ToolChoice.None,
                    "required" => ToolChoice.Required,
                    _ => throw new BadRequestException("tool_choice must be none, auto, required or a function.", "tool_choice")
                };
            }

            if (value.ValueKind == JsonValueKind.Object
                && value.TryGetProperty("function", out var function)
                && function.TryGetProperty("name", out var name))
            {
                var forced = name.GetString() ?? string.Empty;
                if (!tools.Where(IsFunction).Any(o => o.Function.Name == forced))
                    throw new BadRequestException($"tool_choice names the tool '{forced}', which is not in 'tools'.", "tool_choice");
                return ToolChoice.Function(forced);
            }

            throw new BadRequestException("tool_choice must be none, auto, required or a function.", "tool_choice");
        }

        /// <summary>
        /// Adds the stored system prompt when the request has none.
        /// </summary>
        private List<ChatMessage> PrepareMessages(ModelProfile profile, IReadOnlyList<ChatMessage> source, int? systemPromptId)
        {
            var messages = source.Select(o => new ChatMessage(o.Role, o.Content) { Name = o.Name, ToolCalls = o.ToolCalls, ToolCallId = o.ToolCallId }).ToList();

            bool hasSystem = messages.Count > 0 && messages[0].Role is "system" or "developer"
                && !(messages[0].Content ?? string.Empty).StartsWith(ChatRunner.SummaryHeader, StringComparison.Ordinal);

            if (!hasSystem)
            {
                var promptId = systemPromptId ?? profile.SystemPromptId;
                if (promptId.HasValue)
                {
                    var stored = systemPrompts.Get(promptId.Value)
                        ?? throw new BadRequestException($"The system prompt {promptId.Value} does not exist.", "system_prompt_id");
                    messages.Insert(0, new ChatMessage("system", stored.Content));
                }
            }

            return messages;
        }

        /// <summary>
        /// The request's compaction options, with the compaction prompt (the request's, the model's, or the first) from the database.
        /// </summary>
        private CompactionSettings ToCompactionSettings(ModelProfile profile, CompactionOptions? options)
        {
            var defaults = new CompactionSettings();
            var promptId = options?.PromptId ?? profile.CompactionPromptId;
            var prompt = (promptId.HasValue ? compactionPrompts.Get(promptId.Value) : null) ?? compactionPrompts.List().FirstOrDefault();

            return new CompactionSettings
            {
                Enabled = options?.Enabled ?? defaults.Enabled,
                Threshold = options?.Threshold ?? defaults.Threshold,
                KeepRecent = options?.KeepRecent ?? defaults.KeepRecent,
                MaxSummaryTokens = options?.MaxSummaryTokens ?? defaults.MaxSummaryTokens,
                Instructions = prompt != null ? new CompactionInstructions(prompt.SystemPrompt, prompt.InstructionTemplate) : defaults.Instructions
            };
        }

        /// <summary>
        /// POST /v1/context/compact: compacts a conversation on request.
        /// </summary>
        public async Task<CompactionInfo> CompactAsync(ContextRequest request, CancellationToken cancellationToken)
        {
            if (request.Messages.Count == 0) throw new BadRequestException("'messages' must contain at least one message.", "messages");

            using var lease = await models.AcquireAsync(request.Model, cancellationToken);
            return await Task.Run(() =>
            {
                var messages = PrepareMessages(lease.Profile, request.Messages, request.SystemPromptId);
                return runner.Compact(lease.Model, messages, request.MaxTokens, ToCompactionSettings(lease.Profile, request.Compaction), cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// POST /v1/context/tokens: how much of the context window a conversation uses.
        /// </summary>
        public async Task<object> CountAsync(ContextRequest request, CancellationToken cancellationToken)
        {
            using var lease = await models.AcquireAsync(request.Model, cancellationToken);
            var model = lease.Model;
            var messages = PrepareMessages(lease.Profile, request.Messages, request.SystemPromptId);
            int tokens = ChatRunner.CountPromptTokens(model, messages);
            return new
            {
                model = model.Definition.Id,
                prompt_tokens = tokens,
                context_length = model.Definition.ContextLength,
                fraction = Math.Round((double)tokens / model.Definition.ContextLength, 4)
            };
        }
    }
}
