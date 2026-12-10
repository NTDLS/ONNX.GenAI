using LocalAI.Server.Data.Models;
using LocalAI.Server.Data.Repositories;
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
            LoadTime = stopwatch.Elapsed;
        }

        /// <summary>
        /// Tokens that stand for tags the server parses (thinking and tool calls). Some tokenizers mark them as
        /// special, and special tokens are left out when decoding, so they are mapped to their text by id.
        /// </summary>
        public Dictionary<int, string> MarkerTokens { get; }

        private static readonly string[] Markers =
            ["<think>", "</think>", "<tool_call>", "</tool_call>", "<|tool_call|>", "<|/tool_call|>"];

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

        public void Dispose()
        {
            Tokenizer.Dispose();
            Model.Dispose();
        }
    }

    /// <summary>
    /// Exclusive use of a loaded model. Inference is CPU bound, so one request runs at a time;
    /// dispose the lease to let the next request in.
    /// </summary>
    public sealed class ModelLease(LoadedModel model, Action release) : IDisposable
    {
        private int _released;

        public LoadedModel Model { get; } = model;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                Model.LastUsedUtc = DateTime.UtcNow;
                release();
            }
        }
    }

    public sealed class ModelNotFoundException(string message) : Exception(message);
    public sealed class ModelUnavailableException(string message) : Exception(message);

    /// <summary>
    /// Loads models on demand and keeps at most <c>MaxLoadedModels</c> of them in memory (least recently used are unloaded).
    /// </summary>
    public sealed class ModelManager(ModelProfileRepository profiles, SettingRepository settings, ModelLocator locator,
        ILogger<ModelManager> logger) : IDisposable
    {
        private readonly SemaphoreSlim _lock = new(1, 1);
        private readonly Dictionary<string, LoadedModel> _loaded = new(StringComparer.OrdinalIgnoreCase);

        public bool IsLoaded(string id)
        {
            lock (_loaded) return _loaded.ContainsKey(id);
        }

        /// <summary>
        /// Waits for exclusive use of the model, loading it first when needed.
        /// </summary>
        public async Task<ModelLease> AcquireAsync(string id, CancellationToken cancellationToken)
        {
            var profile = profiles.Get(id) ?? throw new ModelNotFoundException($"The model '{id}' does not exist.");
            if (!profile.IsEnabled) throw new ModelUnavailableException($"The model '{id}' is disabled.");

            await _lock.WaitAsync(cancellationToken);
            try
            {
                var model = await Task.Run(() => GetOrLoad(profile), cancellationToken);
                return new ModelLease(model, () => _lock.Release());
            }
            catch
            {
                _lock.Release();
                throw;
            }
        }

        public async Task<bool> UnloadAsync(string id)
        {
            await _lock.WaitAsync();
            try
            {
                lock (_loaded)
                {
                    if (_loaded.Remove(id, out var model))
                    {
                        model.Dispose();
                        logger.LogInformation("Unloaded {Model}.", id);
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                _lock.Release();
            }
        }

        //Called while holding _lock.
        private LoadedModel GetOrLoad(ModelProfile profile)
        {
            var key = $"{profile.Path}|{profile.Variant}";

            lock (_loaded)
            {
                if (_loaded.TryGetValue(profile.Id, out var existing))
                {
                    if (existing.LocationKey == key)
                    {
                        existing.Profile = profile; //Settings may have been edited.
                        return existing;
                    }
                    _loaded.Remove(profile.Id);
                    existing.Dispose();
                }

                int maxLoaded = Math.Max(1, settings.GetInt("MaxLoadedModels", 1));
                while (_loaded.Count >= maxLoaded)
                {
                    var oldest = _loaded.Values.OrderBy(o => o.LastUsedUtc).First();
                    _loaded.Remove(oldest.Profile.Id);
                    oldest.Dispose();
                    logger.LogInformation("Unloaded {Model} to make room.", oldest.Profile.Id);
                }
            }

            string? problem = locator.CheckAvailability(profile);
            if (problem != null) throw new ModelUnavailableException($"The model '{profile.Id}' is not available: {problem}");

            var resolved = locator.Resolve(profile);
            logger.LogInformation("Loading {Model} from {Directory}...", profile.Id, resolved.ConfigDirectory);
            //0 lets ONNX Runtime decide (one thread per physical core).
            int intraOpThreads = Math.Max(0, settings.GetInt("IntraOpThreads", 0));
            var model = new LoadedModel(profile, resolved, key, intraOpThreads);
            logger.LogInformation("Loaded {Model} in {Seconds:n1}s.", profile.Id, model.LoadTime.TotalSeconds);

            lock (_loaded)
            {
                _loaded[profile.Id] = model;
            }
            return model;
        }

        public void Dispose()
        {
            lock (_loaded)
            {
                foreach (var model in _loaded.Values) model.Dispose();
                _loaded.Clear();
            }
        }
    }
}
