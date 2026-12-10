using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalAI.Server.OpenAi
{
    /// <summary>
    /// The JSON options used for every API request and response (snake_case, nulls omitted).
    /// </summary>
    public static class ApiJson
    {
        public static readonly JsonSerializerOptions Options = Configure(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        public static JsonSerializerOptions Configure(JsonSerializerOptions options)
        {
            options.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            options.PropertyNameCaseInsensitive = true;
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }
    }
}
