namespace LocalAI.Server.Inference
{
    /// <summary>
    /// The folder that ONNX Runtime GenAI loads a model from (it holds a genai_config.json).
    /// </summary>
    public sealed record ResolvedModel(string ConfigDirectory, string Description, bool Generated);
}
