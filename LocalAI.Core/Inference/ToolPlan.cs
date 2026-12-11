using LocalAI.Core.Chat;
using LocalAI.Core.Formats;

namespace LocalAI.Core.Inference
{
    /// <summary>
    /// The tools offered to the model for one request, and whether it must call one.
    /// </summary>
    public sealed class ToolPlan
    {
        public required ToolSyntax Syntax { get; init; }
        public IReadOnlyList<ToolDefinition> Tools { get; init; } = [];
        /// <summary>The model must call a tool.</summary>
        public bool Required { get; init; }
        /// <summary>The model must call this tool.</summary>
        public string? ForcedName { get; init; }

        public string StartTag => Syntax.StartTag;
        public string EndTag => Syntax.EndTag;

        /// <summary>
        /// Text placed at the start of the assistant's reply so the model has to write a call.
        /// </summary>
        public string? Prefill() => Syntax.Prefill(Required, ForcedName);

        /// <summary>
        /// Builds the plan for a request; null when no tools are offered.
        /// </summary>
        public static ToolPlan? Create(ModelDefinition model, IReadOnlyList<ToolDefinition>? tools, ToolChoice? choice)
        {
            choice ??= ToolChoice.Auto;
            var offered = tools?.Where(o => o.Type == "function" && !string.IsNullOrWhiteSpace(o.Function?.Name)).ToList() ?? [];
            if (offered.Count == 0 || choice.Mode == ToolChoiceMode.None) return null;

            if (choice.Mode == ToolChoiceMode.Function && !offered.Any(o => o.Function.Name == choice.FunctionName))
            {
                throw new ArgumentException($"The tool choice names the tool '{choice.FunctionName}', which is not offered.", nameof(choice));
            }
            if (model.ToolSyntax == null)
            {
                throw new NotSupportedException($"The model '{model.Id}' was not trained to call tools.");
            }

            return new ToolPlan
            {
                Syntax = model.ToolSyntax,
                Tools = offered,
                Required = choice.Mode == ToolChoiceMode.Required,
                ForcedName = choice.Mode == ToolChoiceMode.Function ? choice.FunctionName : null
            };
        }
    }
}
