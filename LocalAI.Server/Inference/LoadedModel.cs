using LocalAI.Server.Data.Models;
using Microsoft.ML.OnnxRuntimeGenAI;
using System.Diagnostics;

namespace LocalAI.Server.Inference
{
    /// <summary>
    /// A model that is loaded into memory with its tokenizer.
    /// </summary>
    public sealed class LoadedModel : IDisposable
    {
        public ModelProfile Profile { get; internal set; }
        public ResolvedModel Resolved { get; }
        public Model Model { get; }
        public Tokenizer Tokenizer { get; }
        public HashSet<int> EosTokenIds { get; }
        public string LocationKey { get; }
        public DateTime LastUsedUtc { get; internal set; } = DateTime.UtcNow;
        public TimeSpan LoadTime { get; }

        internal LoadedModel(ModelProfile profile, ResolvedModel resolved, string locationKey, int intraOpThreads)
        {
            Profile = profile;
            Resolved = resolved;
            LocationKey = locationKey;

            var stopwatch = Stopwatch.StartNew();
            using (var config = new Config(resolved.ConfigDirectory))
            {
                //CPU execution.
                config.ClearProviders();
                if (intraOpThreads > 0)
                {
                    //On hybrid CPUs (performance + efficiency cores) using every core is slower than using the fast ones.
                    config.Overlay("{\"model\":{\"decoder\":{\"session_options\":{\"intra_op_num_threads\":" + intraOpThreads + "}}}}");
                }
                Model = new Model(config);
            }
            Tokenizer = new Tokenizer(Model);
            EosTokenIds = [.. Tokenizer.GetEosTokenIds().ToArray()];
            MarkerTokens = FindMarkerTokens();
            _tokenizerAddsBos = TokenizerAddsBos();
            LoadTime = stopwatch.Elapsed;
        }

        private readonly bool _tokenizerAddsBos;

        /// <summary>
        /// Llama 3 and Gemma prompts start with a BOS token. Some tokenizers add it while encoding and some do not,
        /// so the text is added only when the tokenizer will not add it (one BOS, never two or none).
        /// </summary>
        public string BosText => _tokenizerAddsBos ? string.Empty : Profile.ChatFormat switch
        {
            ChatFormat.Llama3 => "<|begin_of_text|>",
            ChatFormat.Gemma => "<bos>",
            _ => string.Empty
        };

        private bool TokenizerAddsBos()
        {
            using var sequences = Tokenizer.Encode("Hi");
            var ids = sequences[0];
            return ids.Length > 0 && ids[0] == Tokenizer.GetBosTokenId();
        }

        /// <summary>
        /// Encodes a prompt made by <see cref="ChatFormatter"/>, with the BOS token the model expects.
        /// </summary>
        public Sequences EncodePrompt(string prompt) => Tokenizer.Encode(BosText + prompt);

        /// <summary>
        /// Tokens that stand for tags the server parses (thinking and tool calls). Some tokenizers mark them as
        /// special, and special tokens are left out when decoding, so they are mapped to their text by id.
        /// </summary>
        public Dictionary<int, string> MarkerTokens { get; }

        private static readonly string[] Markers =
            ["<think>", "</think>", "<tool_call>", "</tool_call>", "<|tool_call|>", "<|/tool_call|>", "<|python_tag|>"];

        private Dictionary<int, string> FindMarkerTokens()
        {
            var result = new Dictionary<int, string>();
            int bos = Tokenizer.GetBosTokenId();
            foreach (var marker in Markers)
            {
                using var sequences = Tokenizer.Encode(marker);
                var ids = sequences[0].ToArray().Where(o => o != bos).ToArray();
                if (ids.Length == 1) result[ids[0]] = marker;
            }
            return result;
        }

        public int CountTokens(string text)
        {
            using var sequences = Tokenizer.Encode(text);
            return sequences[0].Length;
        }

        /// <summary>The number of tokens of a prompt made by <see cref="ChatFormatter"/>, BOS included.</summary>
        public int CountPromptTokens(string prompt)
        {
            using var sequences = EncodePrompt(prompt);
            return sequences[0].Length;
        }

        public void Dispose()
        {
            Tokenizer.Dispose();
            Model.Dispose();
        }
    }
}
