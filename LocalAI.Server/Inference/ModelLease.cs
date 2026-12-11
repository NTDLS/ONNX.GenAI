using LocalAI.Core.Inference;
using LocalAI.Server.Data.Models;

namespace LocalAI.Server.Inference
{
    /// <summary>
    /// Exclusive use of a loaded model. Inference is CPU bound, so one request runs at a time;
    /// dispose the lease to let the next request in.
    /// </summary>
    public sealed class ModelLease(LoadedModel model, ModelProfile profile, Action release) : IDisposable
    {
        private int _released;

        public LoadedModel Model { get; } = model;

        /// <summary>The stored settings the model was acquired with.</summary>
        public ModelProfile Profile { get; } = profile;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                Model.LastUsedUtc = DateTime.UtcNow;
                release();
            }
        }
    }
}
