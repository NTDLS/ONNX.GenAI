namespace LocalAI.Server.Data.Models
{
    /// <summary>
    /// How a model was trained to call tools (functions).
    /// </summary>
    public enum ToolFormat
    {
        /// <summary>The model was not trained to call tools.</summary>
        None,
        /// <summary>Tools in a &lt;tools&gt; block of the system prompt, calls in &lt;tool_call&gt; tags (Qwen2.5, Qwen3).</summary>
        Hermes,
        /// <summary>Tools in &lt;|tool|&gt; of the system prompt, calls in &lt;|tool_call|&gt; tags (Phi-4-mini).</summary>
        Phi4
    }
}
