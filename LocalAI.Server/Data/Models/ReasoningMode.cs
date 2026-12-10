namespace LocalAI.Server.Data.Models
{
    /// <summary>
    /// How a model's reasoning ("thinking") output is controlled.
    /// </summary>
    public enum ReasoningMode
    {
        /// <summary>The model does not produce reasoning.</summary>
        None,
        /// <summary>The model can think or not, per request (e.g. Qwen3).</summary>
        Toggle,
        /// <summary>The model always reasons before answering (e.g. Phi-4-mini-reasoning).</summary>
        Always
    }
}
