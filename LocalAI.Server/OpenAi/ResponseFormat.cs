namespace LocalAI.Server.OpenAi
{
    public sealed class ResponseFormat
    {
        /// <summary>text, json_object or json_schema.</summary>
        public string Type { get; set; } = "text";
        public JsonSchemaFormat? JsonSchema { get; set; }
    }
}
