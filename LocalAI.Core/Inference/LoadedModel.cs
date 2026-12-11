using Microsoft.ML.OnnxRuntimeGenAI;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace LocalAI.Core.Inference
{
    /// <summary>
    /// A model that is loaded into memory with its tokenizer.
    /// </summary>
    public sealed class LoadedModel : IDisposable
    {
        private ModelDefinition _definition;
        private readonly bool _tokenizerAddsBos;
        //The character the tokenizer stands in for a space (SentencePiece's "▁"), when its decoder turns it back into one.
        private readonly string? _spaceMarker;

        public ResolvedModel Resolved { get; }
        public Model Model { get; }
        public Tokenizer Tokenizer { get; }
        public HashSet<int> EosTokenIds { get; }
        /// <summary>The folder and variant the model was loaded from; a different one needs a reload.</summary>
        public string LocationKey { get; }
        public DateTime LastUsedUtc { get; set; } = DateTime.UtcNow;
        public TimeSpan LoadTime { get; }

        /// <summary>
        /// Loads the model from the resolved folder on the CPU.
        /// </summary>
        /// <param name="intraOpThreads">CPU threads; 0 lets ONNX Runtime decide (one per physical core).</param>
        public LoadedModel(ModelDefinition definition, ResolvedModel resolved, int intraOpThreads = 0)
        {
            Resolved = resolved;
            LocationKey = KeyOf(definition);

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
            _tokenizerAddsBos = TokenizerAddsBos();
            _spaceMarker = FindSpaceMarker(resolved.ConfigDirectory);
            _definition = definition;
            MarkerTokens = FindMarkerTokens(definition);
            LoadTime = stopwatch.Elapsed;
        }

        /// <summary>The key that identifies where a definition loads from.</summary>
        public static string KeyOf(ModelDefinition definition) => $"{definition.Path}|{definition.Variant}";

        /// <summary>
        /// How the model is talked to. It may be replaced (settings edited) as long as the location stays the same.
        /// </summary>
        public ModelDefinition Definition
        {
            get => _definition;
            set
            {
                _definition = value;
                MarkerTokens = FindMarkerTokens(value);
            }
        }

        /// <summary>
        /// Some formats start with a BOS token. Some tokenizers add it while encoding and some do not,
        /// so the text is added only when the tokenizer will not add it (one BOS, never two or none).
        /// </summary>
        public string BosText => _tokenizerAddsBos ? string.Empty : Definition.ChatTemplate.BosText;

        private bool TokenizerAddsBos()
        {
            using var sequences = Tokenizer.Encode("Hi");
            var ids = sequences[0];
            return ids.Length > 0 && ids[0] == Tokenizer.GetBosTokenId();
        }

        /// <summary>
        /// Encodes a prompt made by <see cref="Formats.PromptBuilder"/>, with the BOS token the model expects.
        /// </summary>
        public Sequences EncodePrompt(string prompt) => Tokenizer.Encode(BosText + prompt);

        /// <summary>
        /// Text decoded from tokens, finished the way the tokenizer's own decoder would. ONNX Runtime only turns a space marker
        /// at the start of a token back into a space, so tokens made of several (runs of spaces, as Gemma has) kept them.
        /// </summary>
        public string FinishDecoded(string text)
            => _spaceMarker != null && text.Contains(_spaceMarker, StringComparison.Ordinal) ? text.Replace(_spaceMarker, " ") : text;

        /// <summary>
        /// The space marker that tokenizer.json's decoder replaces with a space ("Replace" decoder, alone or in a sequence).
        /// </summary>
        private static string? FindSpaceMarker(string directory)
        {
            var path = System.IO.Path.Combine(directory, "tokenizer.json");
            if (!File.Exists(path)) return null;
            try
            {
                var decoder = JsonNode.Parse(File.ReadAllText(path))?["decoder"];
                var decoders = decoder?["type"]?.GetValue<string>() == "Sequence" && decoder["decoders"] is JsonArray list ? list.ToArray() : [decoder];
                foreach (var item in decoders)
                {
                    if (item?["type"]?.GetValue<string>() != "Replace" || item["content"]?.GetValue<string>() != " ") continue;
                    if (item["pattern"]?["String"]?.GetValue<string>() is { Length: > 0 } marker) return marker;
                }
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
            {
                //An unreadable tokenizer.json only means the decoded text is used as it is.
            }
            return null;
        }

        /// <summary>
        /// Tokens that stand for tags the parsers look for (thinking and tool calls). Some tokenizers mark them as
        /// special, and special tokens are left out when decoding, so they are mapped to their text by id.
        /// </summary>
        public IReadOnlyDictionary<int, string> MarkerTokens { get; private set; }

        private Dictionary<int, string> FindMarkerTokens(ModelDefinition definition)
        {
            var markers = new List<string> { ReasoningParser.ThinkOpen, ReasoningParser.ThinkClose };
            if (definition.ToolSyntax is { } syntax) markers.AddRange([syntax.StartTag, syntax.EndTag]);

            var result = new Dictionary<int, string>();
            int bos = Tokenizer.GetBosTokenId();
            foreach (var marker in markers)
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

        /// <summary>The number of tokens of a prompt made by <see cref="Formats.PromptBuilder"/>, BOS included.</summary>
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
