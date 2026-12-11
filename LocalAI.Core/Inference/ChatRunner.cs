using LocalAI.Core.Chat;
using LocalAI.Core.Formats;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

namespace LocalAI.Core.Inference
{
    /// <summary>
    /// Runs chat completions on a loaded model: applies JSON mode, reasoning and tool settings, keeps the
    /// conversation inside the context window by compacting it, and generates the reply.
    /// A loaded model runs one request at a time; callers must not share it between threads.
    /// </summary>
    public sealed class ChatRunner(GenerationEngine engine, ILogger<ChatRunner>? logger = null)
    {
        /// <summary>The first line of the system message that holds a compaction summary.</summary>
        public const string SummaryHeader = "[Summary of the earlier conversation]";

        private readonly ILogger _logger = logger ?? NullLogger<ChatRunner>.Instance;

        public ChatRunner() : this(new GenerationEngine())
        {
        }

        /// <summary>
        /// Runs a chat completion on a worker thread, streaming what it produces.
        /// </summary>
        public async IAsyncEnumerable<ChatStreamItem> RunAsync(LoadedModel model, ChatOptions options,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var channel = Channel.CreateUnbounded<ChatStreamItem>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

            var worker = Task.Run(() =>
            {
                try
                {
                    Run(model, options, item => channel.Writer.TryWrite(item), cancellationToken);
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
                //Return only once generation has actually stopped, so the model is free again.
                await worker;
            }
        }

        /// <summary>
        /// Runs a chat completion, reporting what it produces as it goes.
        /// </summary>
        public GenerationStats Run(LoadedModel model, ChatOptions options, Action<ChatStreamItem> emit, CancellationToken cancellationToken = default)
        {
            Validate(options);
            var definition = model.Definition;

            var tools = ToolPlan.Create(definition, options.Tools, options.ToolChoice);
            bool thinking = ResolveThinking(definition, options.Thinking);
            if (tools?.Prefill() != null && definition.ReasoningMode == ReasoningMode.Toggle)
            {
                thinking = false; //A forced call starts the reply, so there is no room to think first.
            }
            //Constrained JSON would prevent tool calls, so JSON mode only applies when no tools are offered.
            string? jsonSchema = tools == null ? ResolveJsonSchema(options) : null;

            int maxTokens = options.MaxTokens ?? definition.DefaultMaxTokens;
            var messages = options.Messages.ToList();

            var (fitted, compaction) = FitToContext(model, messages, maxTokens, thinking, options.Compaction, force: false, cancellationToken, tools);
            if (compaction != null)
            {
                emit(new CompactionItem(compaction));
            }

            //The JSON instructions are added after compaction so that the history given back to the client stays clean.
            fitted = AddJsonInstruction(fitted, jsonSchema, options.JsonMode);
            var prompt = PromptBuilder.Build(definition.ChatTemplate, fitted, DisableThinkingPrefill(definition, thinking),
                tools, definition.ToolSyntax);
            int promptTokens = model.CountPromptTokens(prompt);
            int available = definition.ContextLength - promptTokens;
            if (available < 1)
            {
                throw new ContextLengthExceededException(promptTokens, definition.ContextLength);
            }

            var settings = new GenerationSettings
            {
                MaxTokens = Math.Min(maxTokens, available),
                Temperature = options.Temperature ?? definition.Temperature,
                TopP = options.TopP ?? definition.TopP,
                TopK = options.TopK ?? definition.TopK,
                RepetitionPenalty = options.RepetitionPenalty ?? definition.RepetitionPenalty,
                Seed = options.Seed,
                JsonSchema = jsonSchema,
                ParseReasoning = definition.ReasoningMode == ReasoningMode.Always || (definition.ReasoningMode == ReasoningMode.Toggle && thinking),
                StopSequences = [.. options.StopSequences],
                Tools = tools
            };

            var stats = engine.Generate(model, prompt, settings, text => emit(new TextItem(text)), cancellationToken);
            emit(new DoneItem(stats));
            return stats;
        }

        private static void Validate(ChatOptions options)
        {
            if (options.Messages.Count == 0) throw new ArgumentException("There must be at least one message.", nameof(options));
            if (options.MaxTokens is < 1) throw new ArgumentException("MaxTokens must be at least 1.", nameof(options));
            if (options.JsonMode == JsonMode.Schema && string.IsNullOrWhiteSpace(options.JsonSchema))
                throw new ArgumentException("A JSON schema is required for JsonMode.Schema.", nameof(options));
        }

        private static List<ChatMessage> AddJsonInstruction(List<ChatMessage> source, string? jsonSchema, JsonMode mode)
        {
            if (jsonSchema == null) return source;
            var messages = source.Select(Copy).ToList();
            var instruction = mode == JsonMode.Schema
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
            return messages;
        }

        private static ChatMessage Copy(ChatMessage o)
            => new(o.Role, o.Content) { Name = o.Name, ToolCalls = o.ToolCalls, ToolCallId = o.ToolCallId };

        /// <summary>Whether the model thinks for this request.</summary>
        public static bool ResolveThinking(ModelDefinition definition, bool? requested) => definition.ReasoningMode switch
        {
            ReasoningMode.None => false,
            ReasoningMode.Always => true,
            _ => requested ?? true
        };

        private static bool DisableThinkingPrefill(ModelDefinition definition, bool thinking)
            => definition.ReasoningMode == ReasoningMode.Toggle && !thinking;

        private static string? ResolveJsonSchema(ChatOptions options) => options.JsonMode switch
        {
            JsonMode.Object => """{"type":"object"}""",
            JsonMode.Schema => options.JsonSchema,
            _ => null
        };

        #region Context and compaction.

        /// <summary>
        /// Counts the tokens of the prompt that would be sent for these messages.
        /// </summary>
        public static int CountPromptTokens(LoadedModel model, IReadOnlyList<ChatMessage> messages, bool thinking = false, ToolPlan? tools = null)
            => model.CountPromptTokens(PromptBuilder.Build(model.Definition.ChatTemplate, messages,
                DisableThinkingPrefill(model.Definition, thinking), tools, model.Definition.ToolSyntax));

        /// <summary>
        /// Compacts a conversation now, whether or not it is close to the context window.
        /// </summary>
        public CompactionInfo Compact(LoadedModel model, IReadOnlyList<ChatMessage> messages, int? maxTokens = null,
            CompactionSettings? settings = null, CancellationToken cancellationToken = default)
        {
            if (messages.Count == 0) throw new ArgumentException("There must be at least one message.", nameof(messages));
            var (_, info) = FitToContext(model, [.. messages], maxTokens ?? model.Definition.DefaultMaxTokens, thinking: false,
                settings ?? new CompactionSettings(), force: true, cancellationToken);
            return info!;
        }

        /// <summary>
        /// Compacts the conversation when it is close to the context window (or always, when forced).
        /// Returns the messages to use and, when anything changed, a description of the compaction.
        /// </summary>
        public (List<ChatMessage> Messages, CompactionInfo? Info) FitToContext(LoadedModel model, List<ChatMessage> messages,
            int maxTokens, bool thinking, CompactionSettings settings, bool force, CancellationToken cancellationToken, ToolPlan? tools = null)
        {
            var definition = model.Definition;
            int limit = definition.ContextLength;
            double threshold = Math.Clamp(settings.Threshold, 0.1, 1.0);
            int reserve = Math.Min(maxTokens, limit / 4);
            int before = CountPromptTokens(model, messages, thinking, tools);

            bool needed = before > limit * threshold || before + reserve > limit;
            if (!force && !needed)
            {
                return (messages, null);
            }

            if (!force && !settings.Enabled)
            {
                if (before + 1 > limit) throw new ContextLengthExceededException(before, limit);
                return (messages, null); //Compaction is off; generation gets whatever room is left.
            }

            var info = new CompactionInfo { TokensBefore = before };
            var result = Compact(model, messages, settings, info, cancellationToken);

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

            _logger.LogInformation("Compacted a conversation for {Model}: {Before} -> {After} tokens, {Count} messages summarized.",
                definition.Id, before, after, info.SummarizedMessages);

            return (result, info);
        }

        private static string AppendNote(string? note, string text) => note == null ? text : $"{note} {text}";

        private List<ChatMessage> Compact(LoadedModel model, List<ChatMessage> messages, CompactionSettings settings,
            CompactionInfo info, CancellationToken cancellationToken)
        {
            var definition = model.Definition;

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

            int keep = Math.Max(1, settings.KeepRecent);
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

            int summaryTokens = Math.Clamp(settings.MaxSummaryTokens, 64, Math.Max(64, definition.ContextLength / 4));
            var summary = Summarize(model, settings.Instructions, older, previousSummary, summaryTokens, cancellationToken);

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
        private string Summarize(LoadedModel model, CompactionInstructions prompt, List<ChatMessage> older, string? previousSummary,
            int summaryTokens, CancellationToken cancellationToken)
        {
            var definition = model.Definition;
            bool reasons = definition.ReasoningMode == ReasoningMode.Always;
            //Models that always reason need room to think before they write the summary.
            int generationTokens = reasons ? summaryTokens + 2048 : summaryTokens;

            int overhead = model.CountTokens(BuildInstruction(prompt, previousSummary ?? string.Empty, string.Empty, summaryTokens))
                + model.CountTokens(prompt.SystemPrompt) + 64;
            int chunkBudget = definition.ContextLength - generationTokens - overhead - summaryTokens;
            if (chunkBudget < 256)
            {
                generationTokens = summaryTokens;
                chunkBudget = Math.Max(256, definition.ContextLength - generationTokens - overhead - summaryTokens);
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
                var text = PromptBuilder.Build(definition.ChatTemplate, request, disableThinking: definition.ReasoningMode == ReasoningMode.Toggle);

                var output = new StringBuilder();
                engine.Generate(model, text, new GenerationSettings
                {
                    MaxTokens = generationTokens,
                    Temperature = 0.2,
                    TopP = 0.9,
                    TopK = 20,
                    RepetitionPenalty = 1.05,
                    Seed = 42,
                    ParseReasoning = definition.ReasoningMode != ReasoningMode.None
                }, e =>
                {
                    if (e.Kind == ChatEventKind.Content) output.Append(e.Text);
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

        private static string BuildInstruction(CompactionInstructions prompt, string previousSummary, string transcript, int summaryTokens)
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
            var text = PromptBuilder.StripThinking(message.Content ?? string.Empty).Trim();
            if (message.ToolCalls is { Count: > 0 } calls)
            {
                text = (text + "\n" + string.Join("\n", calls.Select(o => $"[called {o.Function.Name}({o.Function.Arguments})]"))).Trim();
            }
            return $"{role}: {text}";
        }

        #endregion
    }
}
