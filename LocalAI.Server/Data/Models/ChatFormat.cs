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
        Phi4
    }
}
