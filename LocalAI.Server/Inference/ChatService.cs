using LocalAI.Server.Data.Models;
using LocalAI.Server.Data.Repositories;
using LocalAI.Server.OpenAi;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace LocalAI.Server.Inference
{
    public sealed class BadRequestException(string message, string? param = null) : Exception(message)
    {
        public string? Param { get; } = param;
    }

    /// <summary>
    /// What a chat request produces, in order: optionally a compaction, then text, then the final statistics.
    /// </summary>
    public abstract record ChatStreamItem;
    public sealed record CompactionItem(CompactionInfo Info) : ChatStreamItem;
    public sealed record TextItem(ChatTextEvent Event) : ChatStreamItem;
    public sealed record DoneItem(GenerationStats Stats) : ChatStreamItem;

    /// <summary>
    /// Runs chat completions: applies stored system prompts, JSON mode and reasoning settings,
    /// keeps the conversation inside the context window by compacting it, and generates the reply.
    /// </summary>
    public sealed class ChatService(ModelManager models, GenerationEngine engine, SystemPromptRepository systemPrompts,
        CompactionPromptRepository compactionPrompts, BuiltInTools builtInTools, ILogger<ChatService> logger)
    {
        /// <summary>The first line of the system message that holds a compaction summary.</summary>
        public const string SummaryHeader = "[Summary of the earlier conversation]";

        private const double DefaultThreshold = 0.75;
        private const int DefaultKeepRecent = 4;
        private const int DefaultSummaryTokens = 512;

        /// <summary>
        /// Runs a chat completion, streaming what it produces.
        /// </summary>
        public async IAsyncEnumerable<ChatStreamItem> RunAsync(ChatCompletionRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Validate(request);

            var channel = Channel.CreateUnbounded<ChatStreamItem>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

            using var lease = await models.AcquireAsync(request.Model, cancellationToken);

            var worker = Task.Run(() =>
            {
                try
                {
                    Run(lease.Model, request, item => channel.Writer.TryWrite(item), cancellationToken);
                    channel.Writer.TryComplete();
                }
                catch (Exception ex)
                {
                    channel.Writer.TryComplete(ex);
                }
            }, CancellationToken.None);

            try
            {
                await foreach (var item in channel.Reader.ReadAllAsync(CancellationToken.None))
                {
                    yield return item;
                }
            }
            finally
            {
                //Release the model only once generation has actually stopped.
                await worker;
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

        private void Run(LoadedModel model, ChatCompletionRequest request, Action<ChatStreamItem> emit, CancellationToken cancellationToken)
        {
            var profile = model.Profile;
            if (request.BuiltinTools == true)
            {
                request.Tools = [.. request.Tools ?? [], .. builtInTools.Definitions.Where(o => request.Tools?.Any(t => t.Function.Name == o.Function.Name) != true)];
            }
            var tools = ToolPlan.From(profile, request);
            bool thinking = ResolveThinking(profile, request.RequestedThinking());
            if (tools?.Prefill() != null && profile.ReasoningMode == ReasoningMode.Toggle)
            {
                thinking = false; //A forced call starts the reply, so there is no room to think first.
            }
            //Constrained JSON would prevent tool calls, so JSON mode only applies when no tools are offered.
            string? jsonSchema = tools == null ? ResolveJsonSchema(request.ResponseFormat) : null;

            var messages = PrepareMessages(profile, request.Messages, request.SystemPromptId);

            int maxTokens = request.EffectiveMaxTokens ?? profile.DefaultMaxTokens;
            var options = request.Compaction ?? new CompactionOptions();

            var (fitted, compaction) = FitToContext(model, messages, maxTokens, thinking, options, force: false, cancellationToken, tools);
            if (compaction != null)
            {
                emit(new CompactionItem(compaction));
            }

            //The JSON instructions are added after compaction so that the history given back to the client stays clean.
            fitted = AddJsonInstruction(fitted, jsonSchema, request.ResponseFormat);
            var prompt = ChatFormatter.Format(profile.ChatFormat, fitted, disableThinking: DisableThinkingPrefill(profile, thinking),
                tools, profile.ToolFormat);
            int promptTokens = model.CountTokens(prompt);
            int available = profile.ContextLength - promptTokens;
            if (available < 1)
            {
                throw new ContextLengthExceededException(promptTokens, profile.ContextLength);
            }

            var settings = new GenerationSettings
            {
                MaxTokens = Math.Min(maxTokens, available),
                Temperature = request.Temperature ?? profile.Temperature,
                TopP = request.TopP ?? profile.TopP,
                TopK = request.TopK ?? profile.TopK,
                RepetitionPenalty = request.RepetitionPenalty ?? profile.RepetitionPenalty,
                Seed = request.Seed,
                JsonSchema = jsonSchema,
                ParseReasoning = profile.ReasoningMode == ReasoningMode.Always || (profile.ReasoningMode == ReasoningMode.Toggle && thinking),
                StopSequences = request.Stop ?? [],
                Tools = tools
            };

            var stats = engine.Generate(model, prompt, settings, text => emit(new TextItem(text)), cancellationToken);
            emit(new DoneItem(stats));
        }

        /// <summary>
        /// Builds the message list for the model: adds the stored system prompt when the request has none,
        /// and the JSON instructions when JSON output was requested.
        /// </summary>
        public List<ChatMessage> PrepareMessages(ModelProfile profile, IReadOnlyList<ChatMessage> source, int? systemPromptId)
        {
            var messages = source.Select(o => new ChatMessage(o.Role, o.Content) { Name = o.Name, ToolCalls = o.ToolCalls, ToolCallId = o.ToolCallId }).ToList();

            bool hasSystem = messages.Count > 0 && messages[0].Role is "system" or "developer"
                && !(messages[0].Content ?? string.Empty).StartsWith(SummaryHeader, StringComparison.Ordinal);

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

        private static List<ChatMessage> AddJsonInstruction(List<ChatMessage> source, string? jsonSchema, ResponseFormat? responseFormat)
        {
            if (jsonSchema == null) return source;
            var messages = source.Select(o => new ChatMessage(o.Role, o.Content) { Name = o.Name, ToolCalls = o.ToolCalls, ToolCallId = o.ToolCallId }).ToList();
            if (jsonSchema != null)
            {
                var instruction = responseFormat?.Type == "json_schema"
                    ? $"Respond only with a JSON object that matches this JSON schema:\n{jsonSchema}"
                    : "Respond only with a valid JSON object.";

                if (messages.Count > 0 && messages[0].Role is "system" or "developer")
                {
                    messages[0].Content = $"{messages[0].Content}\n\n{instruction}";
                }
                else
                {
                    messages.Insert(0, new ChatMessage("system", instruction));
                }
            }

            return messages;
        }

        public static bool ResolveThinking(ModelProfile profile, bool? requested) => profile.ReasoningMode switch
        {
            ReasoningMode.None => false,
            ReasoningMode.Always => true,
            _ => requested ?? true
        };

        private static bool DisableThinkingPrefill(ModelProfile profile, bool thinking)
            => profile.ReasoningMode == ReasoningMode.Toggle && !thinking;

        private static string? ResolveJsonSchema(ResponseFormat? format) => format?.Type switch
        {
            "json_object" => """{"type":"object"}""",
            "json_schema" => format.JsonSchema!.Schema!.Value.GetRawText(),
            _ => null
        };

        #region Context and compaction.

        /// <summary>
        /// Counts the tokens of the prompt that would be sent for these messages.
        /// </summary>
        public static int CountPromptTokens(LoadedModel model, IReadOnlyList<ChatMessage> messages, bool thinking, ToolPlan? tools = null)
            => model.CountTokens(ChatFormatter.Format(model.Profile.ChatFormat, messages,
                disableThinking: DisableThinkingPrefill(model.Profile, thinking), tools, model.Profile.ToolFormat));

        /// <summary>
        /// Compacts the conversation when it is close to the context window (or always, when forced).
        /// Returns the messages to use and, when anything changed, a description of the compaction.
        /// </summary>
        public (List<ChatMessage> Messages, CompactionInfo? Info) FitToContext(LoadedModel model, List<ChatMessage> messages,
            int maxTokens, bool thinking, CompactionOptions options, bool force, CancellationToken cancellationToken, ToolPlan? tools = null)
        {
            var profile = model.Profile;
            int limit = profile.ContextLength;
            double threshold = Math.Clamp(options.Threshold ?? DefaultThreshold, 0.1, 1.0);
            int reserve = Math.Min(maxTokens, limit / 4);
            int before = CountPromptTokens(model, messages, thinking, tools);

            bool needed = before > limit * threshold || before + reserve > limit;
            if (!force && !needed)
            {
                return (messages, null);
            }

            if (!force && options.Enabled == false)
            {
                if (before + 1 > limit) throw new ContextLengthExceededException(before, limit);
                return (messages, null); //Compaction is off; generation gets whatever room is left.
            }

            var info = new CompactionInfo { TokensBefore = before };
            var result = Compact(model, messages, options, info, cancellationToken);

            //If the kept messages alone are still too large, drop the oldest of them (the latest message is always kept).
            int after = CountPromptTokens(model, result, thinking, tools);
            int target = (int)(limit * threshold);
            while (after + Math.Min(reserve, 256) > limit || (!force && after > target))
            {
                int first = result.FindIndex(o => o.Role is not ("system" or "developer"));
                int conversationCount = result.Count - Math.Max(first, 0);
                if (first < 0 || conversationCount <= 1) break;
                result.RemoveAt(first);
                info.Note = AppendNote(info.Note, "Dropped the oldest kept message to fit the context window.");
                after = CountPromptTokens(model, result, thinking, tools);
            }

            info.TokensAfter = after;
            info.Applied = info.SummarizedMessages > 0 || after < before;
            info.Messages = result;

            if (after >= limit)
            {
                throw new ContextLengthExceededException(after, limit);
            }

            logger.LogInformation("Compacted a conversation for {Model}: {Before} -> {After} tokens, {Count} messages summarized.",
                profile.Id, before, after, info.SummarizedMessages);

            return (result, info);
        }

        private static string AppendNote(string? note, string text) => note == null ? text : $"{note} {text}";

        private List<ChatMessage> Compact(LoadedModel model, List<ChatMessage> messages, CompactionOptions options,
            CompactionInfo info, CancellationToken cancellationToken)
        {
            var profile = model.Profile;

            //Split into: leading system messages, an earlier summary (if any) and the conversation.
            var leading = new List<ChatMessage>();
            string? previousSummary = null;
            int index = 0;
            for (; index < messages.Count && messages[index].Role is "system" or "developer"; index++)
            {
                var content = messages[index].Content ?? string.Empty;
                if (content.StartsWith(SummaryHeader, StringComparison.Ordinal))
                {
                    previousSummary = content[SummaryHeader.Length..].Trim();
                }
                else
                {
                    leading.Add(messages[index]);
                }
            }
            var conversation = messages.Skip(index).ToList();

            int keep = Math.Max(1, options.KeepRecent ?? DefaultKeepRecent);
            if (conversation.Count <= keep)
            {
                keep = Math.Max(1, conversation.Count - 1);
            }

            var older = conversation.Take(conversation.Count - keep).ToList();
            var recent = conversation.Skip(conversation.Count - keep).ToList();

            if (older.Count == 0)
            {
                info.Note = "There were no older messages to summarize.";
                var unchanged = new List<ChatMessage>(leading);
                if (previousSummary != null) unchanged.Add(new ChatMessage("system", $"{SummaryHeader}\n{previousSummary}"));
                unchanged.AddRange(recent);
                return unchanged;
            }

            var promptId = options.PromptId ?? profile.CompactionPromptId;
            var compactionPrompt = (promptId.HasValue ? compactionPrompts.Get(promptId.Value) : null)
                ?? compactionPrompts.List().FirstOrDefault()
                ?? throw new InvalidOperationException("There are no compaction prompts in the database.");

            int summaryTokens = Math.Clamp(options.MaxSummaryTokens ?? DefaultSummaryTokens, 64, Math.Max(64, profile.ContextLength / 4));
            var summary = Summarize(model, compactionPrompt, older, previousSummary, summaryTokens, cancellationToken);

            info.Summary = summary;
            info.SummarizedMessages = older.Count;

            var result = new List<ChatMessage>(leading)
            {
                new("system", $"{SummaryHeader}\n{summary}")
            };
            result.AddRange(recent);
            return result;
        }

        /// <summary>
        /// Summarizes messages into a rolling summary. Transcripts that do not fit the context window are summarized in chunks.
        /// </summary>
        private string Summarize(LoadedModel model, CompactionPrompt prompt, List<ChatMessage> older, string? previousSummary,
            int summaryTokens, CancellationToken cancellationToken)
        {
            var profile = model.Profile;
            bool reasons = profile.ReasoningMode == ReasoningMode.Always;
            //Models that always reason need room to think before they write the summary.
            int generationTokens = reasons ? summaryTokens + 2048 : summaryTokens;

            int overhead = model.CountTokens(BuildInstruction(prompt, previousSummary ?? string.Empty, string.Empty, summaryTokens))
                + model.CountTokens(prompt.SystemPrompt) + 64;
            int chunkBudget = profile.ContextLength - generationTokens - overhead - summaryTokens;
            if (chunkBudget < 256)
            {
                generationTokens = summaryTokens;
                chunkBudget = Math.Max(256, profile.ContextLength - generationTokens - overhead - summaryTokens);
            }

            var chunks = new List<string>();
            var current = new StringBuilder();
            int currentTokens = 0;
            foreach (var message in older)
            {
                var line = TranscriptLine(message);
                int tokens = model.CountTokens(line);
                if (tokens > chunkBudget)
                {
                    //One very long message: keep its beginning and end.
                    double ratio = (double)chunkBudget / tokens;
                    int chars = (int)(line.Length * ratio * 0.9);
                    line = line[..(chars / 2)] + "\n[...]\n" + line[^(chars / 2)..];
                    tokens = model.CountTokens(line);
                }
                if (currentTokens + tokens > chunkBudget && current.Length > 0)
                {
                    chunks.Add(current.ToString());
                    current.Clear();
                    currentTokens = 0;
                }
                current.AppendLine(line).AppendLine();
                currentTokens += tokens;
            }
            if (current.Length > 0) chunks.Add(current.ToString());

            var summary = previousSummary;
            foreach (var chunk in chunks)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var instruction = BuildInstruction(prompt, summary ?? string.Empty, chunk.Trim(), summaryTokens);
                var request = new List<ChatMessage>
                {
                    new("system", prompt.SystemPrompt),
                    new("user", instruction)
                };
                var text = ChatFormatter.Format(profile.ChatFormat, request, disableThinking: profile.ReasoningMode == ReasoningMode.Toggle);

                var output = new StringBuilder();
                var reasoning = new StringBuilder();
                engine.Generate(model, text, new GenerationSettings
                {
                    MaxTokens = generationTokens,
                    Temperature = 0.2,
                    TopP = 0.9,
                    TopK = 20,
                    RepetitionPenalty = 1.05,
                    Seed = 42,
                    ParseReasoning = profile.ReasoningMode != ReasoningMode.None
                }, e =>
                {
                    if (e.Kind == ChatEventKind.Content) output.Append(e.Text);
                    else reasoning.Append(e.Text);
                }, cancellationToken);

                var result = output.ToString().Trim();
                if (result.Length == 0)
                {
                    //The model ran out of room while reasoning; fall back to keeping the transcript's text, shortened.
                    result = chunk.Length > summaryTokens * 3 ? chunk[..(summaryTokens * 3)] + " [...]" : chunk;
                }
                summary = result;
            }

            return summary ?? string.Empty;
        }

        private static string BuildInstruction(CompactionPrompt prompt, string previousSummary, string transcript, int summaryTokens)
        {
            var previous = string.IsNullOrWhiteSpace(previousSummary)
                ? string.Empty
                : $"Summary of the conversation before this transcript (merge it into your summary):\n{previousSummary}\n\n";

            return prompt.InstructionTemplate
                .Replace("{previous_summary}", previous, StringComparison.Ordinal)
                .Replace("{max_words}", Math.Max(30, (int)(summaryTokens * 0.6)).ToString(), StringComparison.Ordinal)
                .Replace("{transcript}", transcript, StringComparison.Ordinal);
        }

        private static string TranscriptLine(ChatMessage message)
        {
            var role = message.Role switch
            {
                "assistant" => "Assistant",
                "system" or "developer" => "System",
                "tool" or "function" => "Tool",
                _ => "User"
            };
            var text = ChatFormatter.StripThinking(message.Content ?? string.Empty).Trim();
            if (message.ToolCalls is { Count: > 0 } calls)
            {
                text = (text + "\n" + string.Join("\n", calls.Select(o => $"[called {o.Function.Name}({o.Function.Arguments})]"))).Trim();
            }
            return $"{role}: {text}";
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
                var model = lease.Model;
                var messages = PrepareMessages(model.Profile, request.Messages, request.SystemPromptId);
                int maxTokens = request.MaxTokens ?? model.Profile.DefaultMaxTokens;
                var (_, info) = FitToContext(model, messages, maxTokens, thinking: false,
                    request.Compaction ?? new CompactionOptions(), force: true, cancellationToken);
                return info!;
            }, cancellationToken);
        }

        /// <summary>
        /// POST /v1/context/tokens: how much of the context window a conversation uses.
        /// </summary>
        public async Task<object> CountAsync(ContextRequest request, CancellationToken cancellationToken)
        {
            using var lease = await models.AcquireAsync(request.Model, cancellationToken);
            var model = lease.Model;
            var messages = PrepareMessages(model.Profile, request.Messages, request.SystemPromptId);
            int tokens = CountPromptTokens(model, messages, thinking: false);
            return new
            {
                model = model.Profile.Id,
                prompt_tokens = tokens,
                context_length = model.Profile.ContextLength,
                fraction = Math.Round((double)tokens / model.Profile.ContextLength, 4)
            };
        }

        #endregion
    }
}
