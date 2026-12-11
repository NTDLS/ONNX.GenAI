using LocalAI.Core;
using LocalAI.Core.Formats;
using LocalAI.Core.Inference;
using LocalAI.Server.Data.Models;

namespace LocalAI.Server.Inference
{
    public static class ModelProfileExtensions
    {
        /// <summary>
        /// The library's view of a stored model: its prompt format and tool syntax are looked up by name.
        /// </summary>
        public static ModelDefinition ToDefinition(this ModelProfile profile, FormatRegistry formats)
        {
            if (!formats.TryGetChatTemplate(profile.ChatFormat, out var template))
                throw new ModelUnavailableException($"The model '{profile.Id}' uses the prompt format '{profile.ChatFormat}', which no model family library provides.");
            if (!formats.TryGetToolSyntax(profile.ToolFormat, out var syntax))
                throw new ModelUnavailableException($"The model '{profile.Id}' uses the tool format '{profile.ToolFormat}', which no model family library provides.");

            return new ModelDefinition
            {
                Id = profile.Id,
                Path = profile.Path,
                Variant = profile.Variant,
                ChatTemplate = template,
                ToolSyntax = syntax,
                ReasoningMode = profile.ReasoningMode,
                ContextLength = profile.ContextLength,
                DefaultMaxTokens = profile.DefaultMaxTokens,
                Temperature = profile.Temperature,
                TopP = profile.TopP,
                TopK = profile.TopK,
                RepetitionPenalty = profile.RepetitionPenalty
            };
        }

        /// <summary>Whether the stored tool format means the model can call tools.</summary>
        public static bool SupportsTools(this ModelProfile profile)
            => !string.IsNullOrWhiteSpace(profile.ToolFormat) && !profile.ToolFormat.Equals(FormatRegistry.NoTools, StringComparison.OrdinalIgnoreCase);
    }
}
