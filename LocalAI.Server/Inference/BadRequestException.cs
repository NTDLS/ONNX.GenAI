namespace LocalAI.Server.Inference
{
    public sealed class BadRequestException(string message, string? param = null) : Exception(message)
    {
        public string? Param { get; } = param;
    }
}
