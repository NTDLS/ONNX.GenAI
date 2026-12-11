using LocalAI.Core.Chat;
using LocalAI.Core.Inference;
using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;
using System.Text;

namespace LocalAI.Core
{
    /// <summary>
    /// A model loaded for chat. This is the simple way to use the library:
    /// <code>
    /// using var model = LocalModel.Load(new ModelDefinition { Path = @"C:\Models\Qwen3-0.6B", ChatTemplate = ChatMLTemplate.Instance });
    /// var reply = model.Chat("Hello!");
    /// </code>
    /// Requests run one at a time (inference is CPU bound); concurrent calls wait their turn.
    /// </summary>
    public sealed class LocalModel : IDisposable
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly ChatRunner _runner;

        public LoadedModel Loaded { get; }
        public ModelDefinition Definition => Loaded.Definition;

        private LocalModel(LoadedModel loaded, ChatRunner runner)
        {
            Loaded = loaded;
            _runner = runner;
        }

        /// <summary>
        /// Loads a model. Throws <see cref="ModelUnavailableException"/> when its files are missing or incomplete.
        /// </summary>
        public static LocalModel Load(ModelDefinition definition, LocalModelOptions? options = null)
        {
            options ??= new LocalModelOptions();
            var loggers = options.LoggerFactory;
            var locator = new ModelLocator(options.PreparedDirectory, loggers?.CreateLogger<ModelLocator>());
            var resolved = locator.Resolve(definition);
            var loaded = new LoadedModel(definition, resolved, options.IntraOpThreads);
            var runner = new ChatRunner(new GenerationEngine(loggers?.CreateLogger<GenerationEngine>()), loggers?.CreateLogger<ChatRunner>());
            return new LocalModel(loaded, runner);
        }

        /// <summary>Sends one user message (with an optional system prompt) and returns the reply.</summary>
        public ChatResult Chat(string message, string? systemPrompt = null, CancellationToken cancellationToken = default)
        {
            var messages = new List<ChatMessage>();
            if (systemPrompt != null) messages.Add(new ChatMessage("system", systemPrompt));
            messages.Add(new ChatMessage("user", message));
            return Chat(new ChatOptions { Messages = messages }, cancellationToken);
        }

        /// <summary>Runs a chat completion and returns the whole reply.</summary>
        public ChatResult Chat(ChatOptions options, CancellationToken cancellationToken = default)
        {
            var content = new StringBuilder();
            var reasoning = new StringBuilder();
            var calls = new List<ToolCall>();
            CompactionInfo? compaction = null;

            var stats = Chat(options, item =>
            {
                switch (item)
                {
                    case CompactionItem c: compaction = c.Info; break;
                    case TextItem { Event.Kind: ChatEventKind.Reasoning } t: reasoning.Append(t.Event.Text); break;
                    case TextItem { Event.Kind: ChatEventKind.ToolCall } t: calls.Add(t.Event.Call!); break;
                    case TextItem t: content.Append(t.Event.Text); break;
                }
            }, cancellationToken);

            return new ChatResult
            {
                Content = content.ToString(),
                Reasoning = reasoning.ToString(),
                ToolCalls = calls,
                Stats = stats,
                Compaction = compaction
            };
        }

        /// <summary>Runs a chat completion, reporting what it produces as it goes (on the calling thread).</summary>
        public GenerationStats Chat(ChatOptions options, Action<ChatStreamItem> onItem, CancellationToken cancellationToken = default)
        {
            _gate.Wait(cancellationToken);
            try
            {
                return _runner.Run(Loaded, options, onItem, cancellationToken);
            }
            finally
            {
                Loaded.LastUsedUtc = DateTime.UtcNow;
                _gate.Release();
            }
        }

        /// <summary>Runs a chat completion on a worker thread and streams what it produces.</summary>
        public async IAsyncEnumerable<ChatStreamItem> ChatStreamAsync(ChatOptions options,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                await foreach (var item in _runner.RunAsync(Loaded, options, cancellationToken))
                {
                    yield return item;
                }
            }
            finally
            {
                Loaded.LastUsedUtc = DateTime.UtcNow;
                _gate.Release();
            }
        }

        /// <summary>The number of prompt tokens these messages use.</summary>
        public int CountPromptTokens(IReadOnlyList<ChatMessage> messages) => ChatRunner.CountPromptTokens(Loaded, messages);

        /// <summary>Summarizes the older part of a conversation now; use the returned messages as the new history.</summary>
        public CompactionInfo Compact(IReadOnlyList<ChatMessage> messages, CompactionSettings? settings = null, CancellationToken cancellationToken = default)
        {
            _gate.Wait(cancellationToken);
            try
            {
                return _runner.Compact(Loaded, messages, settings: settings, cancellationToken: cancellationToken);
            }
            finally
            {
                _gate.Release();
            }
        }

        public void Dispose()
        {
            Loaded.Dispose();
            _gate.Dispose();
        }
    }
}
