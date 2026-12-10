using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    public sealed class ErrorBody
    {
        public string Message { get; set; } = string.Empty;
        public string Type { get; set; } = "invalid_request_error";

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? Param { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public string? Code { get; set; }
    }
}
