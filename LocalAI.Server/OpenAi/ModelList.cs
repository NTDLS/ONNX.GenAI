namespace LocalAI.Server.OpenAi
{
    public sealed class ModelList
    {
        public string Object { get; set; } = "list";
        public List<ModelInfo> Data { get; set; } = [];
    }
}
