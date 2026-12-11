namespace LocalAI.Core
{
    public enum ToolChoiceMode
    {
        /// <summary>The model decides whether to call a tool.</summary>
        Auto,
        /// <summary>The tools are not offered.</summary>
        None,
        /// <summary>The model must call a tool.</summary>
        Required,
        /// <summary>The model must call the named tool.</summary>
        Function
    }

    /// <summary>
    /// Whether, and which, tool the model must call.
    /// </summary>
    public sealed record ToolChoice(ToolChoiceMode Mode, string? FunctionName = null)
    {
        public static readonly ToolChoice Auto = new(ToolChoiceMode.Auto);
        public static readonly ToolChoice None = new(ToolChoiceMode.None);
        public static readonly ToolChoice Required = new(ToolChoiceMode.Required);

        public static ToolChoice Function(string name) => new(ToolChoiceMode.Function, name);
    }
}
