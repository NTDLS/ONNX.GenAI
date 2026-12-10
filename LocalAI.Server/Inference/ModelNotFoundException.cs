namespace LocalAI.Server.Inference
{
    public sealed class ModelNotFoundException(string message) : Exception(message);
}
