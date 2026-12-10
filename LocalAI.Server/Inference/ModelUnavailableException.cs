namespace LocalAI.Server.Inference
{
    public sealed class ModelUnavailableException(string message) : Exception(message);
}
