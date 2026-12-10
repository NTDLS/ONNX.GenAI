using LocalAI.Server.Data.Models;
using LocalAI.Server.OpenAi;
using Microsoft.ML.OnnxRuntimeGenAI;
using System.Diagnostics;
using System.Text;

namespace LocalAI.Server.Inference
{
    public sealed class GenerationSettings
    {
        public int MaxTokens { get; set; } = 512;
        public double Temperature { get; set; } = 0.7;
        public double TopP { get; set; } = 0.9;
        public int TopK { get; set; } = 40;
        public double RepetitionPenalty { get; set; } = 1.0;
        public int? Seed { get; set; }
        /// <summary>When set, output is constrained to JSON that matches this schema.</summary>
        public string? JsonSchema { get; set; }
        /// <summary>Whether the output starts with a &lt;think&gt; block that should be split out.</summary>
        public bool ParseReasoning { get; set; }
        public List<string> StopSequences { get; set; } = [];
        /// <summary>When set, tool calls are parsed out of the content.</summary>
        public ToolPlan? Tools { get; set; }
    }

    public enum ChatEventKind
    {
        Reasoning,
        Content,
        ToolCall
    }

    public readonly record struct ChatTextEvent(ChatEventKind Kind, string Text, ToolCall? Call = null);

    public sealed class GenerationStats
    {
        public int PromptTokens { get; set; }
        public int CompletionTokens { get; set; }
        public int ReasoningTokens { get; set; }
        public string FinishReason { get; set; } = "stop";
        public double PromptMs { get; set; }
        public double GenerationMs { get; set; }
        /// <summary>Set when constrained JSON decoding was requested but the runtime could not provide it.</summary>
        public bool GuidanceUnavailable { get; set; }

        public double TokensPerSecond => GenerationMs > 0 ? CompletionTokens / (GenerationMs / 1000.0) : 0;
    }

    /// <summary>
    /// Runs generation with ONNX Runtime GenAI. Callers must hold a <see cref="ModelLease"/>.
    /// </summary>
    public sealed class GenerationEngine(ILogger<GenerationEngine> logger)
    {
        private static bool? _guidanceSupported;

        /// <summary>
        /// Generates a chat completion and reports reasoning and content as they are produced.
        /// With JSON output and reasoning, the model first thinks freely and the answer is then constrained (two passes).
        /// </summary>
        public GenerationStats Generate(LoadedModel model, string prompt, GenerationSettings settings,
            Action<ChatTextEvent> onText, CancellationToken cancellationToken)
        {
            var stats = new GenerationStats();
            var format = model.Profile.ChatFormat;

            if (settings.JsonSchema != null && settings.ParseReasoning)
            {
                //Pass 1: let the model think, without constraints, until it closes the thinking block.
                var reasoningParser = new ReasoningParser(true);
                var raw = new StringBuilder();
                var pass1 = RunRaw(model, prompt, settings, jsonSchema: null, stats, cancellationToken, text =>
                {
                    raw.Append(text);
                    var (reasoning, _) = reasoningParser.Push(text);
                    if (reasoning.Length > 0) onText(new ChatTextEvent(ChatEventKind.Reasoning, reasoning));
                    if (reasoningParser.State == ReasoningState.Thinking) stats.ReasoningTokens++;
                    return !reasoningParser.ReasoningComplete;
                });

                var (lastReasoning, _) = reasoningParser.Flush();
                if (lastReasoning.Length > 0) onText(new ChatTextEvent(ChatEventKind.Reasoning, lastReasoning));

                if (pass1.FinishReason == "length" && !reasoningParser.ReasoningComplete)
                {
                    stats.FinishReason = "length";
                    return stats;
                }

                //Pass 2: continue after the reasoning with the output constrained to JSON.
                var rawText = raw.ToString();
                var close = rawText.IndexOf(ChatFormatter.ThinkClose, StringComparison.Ordinal);
                var continuation = close >= 0 ? rawText[..(close + ChatFormatter.ThinkClose.Length)] + "\n\n" : string.Empty;
                var remaining = Math.Max(16, settings.MaxTokens - stats.CompletionTokens);
                var pass2Settings = Clone(settings, remaining);
                var firstPromptTokens = stats.PromptTokens;
                var firstPromptMs = stats.PromptMs;
                var used = stats.CompletionTokens;
                var generationMs = stats.GenerationMs;

                var filter = new StopSequenceFilter(ChatFormatter.SafetyStops(format));
                RunRaw(model, prompt + continuation, pass2Settings, settings.JsonSchema, stats, cancellationToken, text =>
                {
                    var safe = filter.Push(text);
                    if (safe.Length > 0) onText(new ChatTextEvent(ChatEventKind.Content, safe));
                    return !filter.Stopped;
                });
                var tail = filter.Flush();
                if (tail.Length > 0) onText(new ChatTextEvent(ChatEventKind.Content, tail));

                stats.PromptTokens = firstPromptTokens;
                stats.PromptMs = firstPromptMs;
                stats.CompletionTokens += used;
                stats.GenerationMs += generationMs;
                return stats;
            }

            {
                var safety = new StopSequenceFilter(ChatFormatter.SafetyStops(format));
                var parser = new ReasoningParser(settings.ParseReasoning && settings.Tools?.Prefill() == null);
                var toolParser = settings.Tools != null ? new ToolCallParser(settings.Tools) : null;
                var stops = new StopSequenceFilter(settings.StopSequences);
                bool userStopped = false;

                void EmitContent(string content)
                {
                    if (content.Length == 0 || userStopped) return;
                    var allowed = stops.Push(content);
                    if (allowed.Length > 0) onText(new ChatTextEvent(ChatEventKind.Content, allowed));
                    userStopped = stops.Stopped;
                }

                void EmitCalls(List<ToolCall> calls)
                {
                    foreach (var call in calls) onText(new ChatTextEvent(ChatEventKind.ToolCall, string.Empty, call));
                }

                void Emit(string reasoning, string content)
                {
                    if (reasoning.Length > 0) onText(new ChatTextEvent(ChatEventKind.Reasoning, reasoning));
                    if (toolParser != null)
                    {
                        var (text, calls) = toolParser.Push(content);
                        EmitContent(text);
                        EmitCalls(calls);
                    }
                    else
                    {
                        EmitContent(content);
                    }
                }

                RunRaw(model, prompt, settings, settings.JsonSchema, stats, cancellationToken, text =>
                {
                    var safe = safety.Push(text);
                    var (reasoning, content) = parser.Push(safe);
                    if (parser.State == ReasoningState.Thinking) stats.ReasoningTokens++;
                    Emit(reasoning, content);
                    return !safety.Stopped && !userStopped;
                });

                var (lastReasoning, lastContent) = parser.Push(safety.Flush());
                Emit(lastReasoning, lastContent);
                var (finalReasoning, finalContent) = parser.Flush();
                Emit(finalReasoning, finalContent);
                if (toolParser != null)
                {
                    var (text, calls) = toolParser.Flush();
                    EmitContent(text);
                    EmitCalls(calls);
                }
                if (!userStopped)
                {
                    var tail = stops.Flush();
                    if (tail.Length > 0) onText(new ChatTextEvent(ChatEventKind.Content, tail));
                }
                if (userStopped || safety.Stopped) stats.FinishReason = "stop";
                if (toolParser?.Calls.Count > 0) stats.FinishReason = "tool_calls";
                return stats;
            }
        }

        private static GenerationSettings Clone(GenerationSettings settings, int maxTokens) => new()
        {
            MaxTokens = maxTokens,
            Temperature = settings.Temperature,
            TopP = settings.TopP,
            TopK = settings.TopK,
            RepetitionPenalty = settings.RepetitionPenalty,
            Seed = settings.Seed,
            JsonSchema = settings.JsonSchema,
            ParseReasoning = false,
            StopSequences = settings.StopSequences
        };

        /// <summary>
        /// The token loop. <paramref name="onText"/> returns false to stop early.
        /// </summary>
        private GenerationStats RunRaw(LoadedModel model, string prompt, GenerationSettings settings, string? jsonSchema,
            GenerationStats stats, CancellationToken cancellationToken, Func<string, bool> onText)
        {
            using var sequences = model.Tokenizer.Encode(prompt);
            int promptTokens = sequences[0].Length;
            stats.PromptTokens = promptTokens;
            stats.CompletionTokens = 0;
            stats.FinishReason = "length";

            int contextLength = model.Profile.ContextLength;
            int maxTokens = Math.Max(1, Math.Min(settings.MaxTokens, contextLength - promptTokens));
            if (promptTokens >= contextLength)
            {
                throw new ContextLengthExceededException(promptTokens, contextLength);
            }

            using var generatorParams = new GeneratorParams(model.Model);
            generatorParams.SetSearchOption("max_length", promptTokens + maxTokens);
            generatorParams.SetSearchOption("min_length", 0);

            bool sample = settings.Temperature > 0.0001;
            generatorParams.SetSearchOption("do_sample", sample);
            if (sample)
            {
                generatorParams.SetSearchOption("temperature", settings.Temperature);
                generatorParams.SetSearchOption("top_p", Math.Clamp(settings.TopP, 0.01, 1.0));
                generatorParams.SetSearchOption("top_k", Math.Max(0, settings.TopK));
            }
            else
            {
                generatorParams.SetSearchOption("top_k", 1);
            }
            generatorParams.SetSearchOption("repetition_penalty", settings.RepetitionPenalty <= 0 ? 1.0 : settings.RepetitionPenalty);
            if (settings.Seed.HasValue)
            {
                generatorParams.SetSearchOption("random_seed", settings.Seed.Value);
            }

            if (jsonSchema != null && _guidanceSupported != false)
            {
                try
                {
                    generatorParams.SetGuidance("json_schema", jsonSchema, false);
                    _guidanceSupported = true;
                }
                catch (Exception ex)
                {
                    _guidanceSupported = false;
                    logger.LogWarning(ex, "Constrained JSON decoding is not available; falling back to prompting.");
                }
            }
            if (jsonSchema != null && _guidanceSupported == false)
            {
                stats.GuidanceUnavailable = true;
            }

            using var generator = new Generator(model.Model, generatorParams);
            using var stream = model.Tokenizer.CreateStream();

            var stopwatch = Stopwatch.StartNew();
            generator.AppendTokenSequences(sequences);

            bool first = true;
            var generationStart = TimeSpan.Zero;

            while (!generator.IsDone())
            {
                cancellationToken.ThrowIfCancellationRequested();

                generator.GenerateNextToken();
                if (first)
                {
                    first = false;
                    stats.PromptMs = stopwatch.Elapsed.TotalMilliseconds;
                    generationStart = stopwatch.Elapsed;
                }

                int token = generator.GetNextTokens()[0];
                stats.CompletionTokens++;

                if (model.EosTokenIds.Contains(token))
                {
                    stats.FinishReason = "stop";
                    break;
                }

                var text = model.MarkerTokens.TryGetValue(token, out var marker) ? marker : stream.Decode(token);
                if (text.Length > 0 && !onText(text))
                {
                    stats.FinishReason = "stop";
                    break;
                }

                if (stats.CompletionTokens >= maxTokens)
                {
                    stats.FinishReason = "length";
                    break;
                }
            }

            stats.GenerationMs = (stopwatch.Elapsed - generationStart).TotalMilliseconds;
            return stats;
        }
    }

    public sealed class ContextLengthExceededException(int promptTokens, int contextLength)
        : Exception($"The prompt is {promptTokens} tokens, which does not fit the model's context window of {contextLength} tokens.")
    {
        public int PromptTokens { get; } = promptTokens;
        public int ContextLength { get; } = contextLength;
    }
}
