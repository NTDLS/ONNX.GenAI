namespace LocalAI.Server.OpenAi
{
    public sealed class ErrorResponse
    {
        public ErrorBody Error { get; set; } = new();

        public ErrorResponse() { }

        public ErrorResponse(string message, string type = "invalid_request_error", string? code = null, string? param = null)
        {
            Error = new ErrorBody { Message = message, Type = type, Code = code, Param = param };
        }
    }
}
