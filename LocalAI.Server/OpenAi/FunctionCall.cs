namespace LocalAI.Server.OpenAi
{
    public sealed class FunctionCall
    {
        public string Name { get; set; } = string.Empty;
        /// <summary>The arguments, as a JSON string.</summary>
        public string Arguments { get; set; } = "{}";
    }
}
