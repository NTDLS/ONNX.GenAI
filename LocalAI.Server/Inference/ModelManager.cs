using LocalAI.Server.Data.Models;
using LocalAI.Server.Data.Repositories;

namespace LocalAI.Server.Inference
{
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
