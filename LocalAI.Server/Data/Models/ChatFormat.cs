namespace LocalAI.Server.Data.Models
{
    /// <summary>
    /// The prompt format that a model was trained with.
    /// </summary>
    public enum ChatFormat
    {
        /// <summary>&lt;|im_start|&gt;role ... &lt;|im_end|&gt; (Qwen).</summary>
        ChatML,
        /// <summary>&lt;|user|&gt;\n ... &lt;|end|&gt;\n (Phi-3).</summary>
        Phi3,
        /// <summary>&lt;|user|&gt; ... &lt;|end|&gt; without new lines (Phi-4).</summary>
        Phi4,
        /// <summary>&lt;|start_header_id|&gt;role&lt;|end_header_id|&gt;\n\n ... &lt;|eot_id|&gt; (Llama 3.x).</summary>
        Llama3,
        /// <summary>&lt;start_of_turn&gt;user\n ... &lt;end_of_turn&gt;\n with "model" for the assistant and no system role (Gemma).</summary>
        Gemma
    }
}
