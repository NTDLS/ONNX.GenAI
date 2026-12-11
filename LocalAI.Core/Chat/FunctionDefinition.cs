using System.Text.Json;

namespace LocalAI.Core.Chat
{
    public sealed class FunctionDefinition
    {
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public JsonElement? Parameters { get; set; }
        public bool? Strict { get; set; }
    }
}
