namespace LocalAI.Server.OpenAi
{
    public sealed class ModelInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Object { get; set; } = "model";
        public long Created { get; set; }
        public string OwnedBy { get; set; } = "local";
        //Extensions.
        public string? DisplayName { get; set; }
        public string? Description { get; set; }
        public int ContextLength { get; set; }
        public int DefaultMaxTokens { get; set; }
        public string Reasoning { get; set; } = "none";
        public bool SupportsJson { get; set; } = true;
        public bool SupportsTools { get; set; }
        public bool Available { get; set; }
        public bool Loaded { get; set; }
        public string? Status { get; set; }
        public ModelDefaults? Defaults { get; set; }
    }
}
