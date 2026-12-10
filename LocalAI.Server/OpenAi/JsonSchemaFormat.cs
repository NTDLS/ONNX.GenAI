using System.Text.Json;

namespace LocalAI.Server.OpenAi
{
    public sealed class JsonSchemaFormat
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public JsonElement? Schema { get; set; }
        public bool? Strict { get; set; }
    }
}
