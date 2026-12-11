namespace LocalAI.Core
{
    public enum JsonMode
    {
        /// <summary>Plain text.</summary>
        None,
        /// <summary>Any JSON object.</summary>
        Object,
        /// <summary>JSON that matches <see cref="ChatOptions.JsonSchema"/>.</summary>
        Schema
    }
}
