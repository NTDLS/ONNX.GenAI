namespace LocalAI.Core.Inference
{
    public sealed class ModelUnavailableException(string message) : Exception(message);
}
