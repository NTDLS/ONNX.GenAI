using LocalAI.Core.Chat;
using LocalAI.Core.Inference;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalAI.Core.Formats
{
    /// <summary>
    /// Turns chat messages into a prompt: the work every format shares (merging system messages, rendering tool calls
    /// and results, removing old reasoning), with the format specific parts delegated to a <see cref="ChatTemplate"/>
    /// and a <see cref="ToolSyntax"/>.
    /// </summary>
    public static partial class PromptBuilder
    {
        /// <summary>
        /// Builds the prompt. When the last message is from the assistant it is left open so the model continues it.
        /// </summary>
        /// <param name="disableThinking">For models that can toggle reasoning: pre-fill an empty thinking block.</param>
        /// <param name="tools">The tools offered to the model, if any.</param>
        /// <param name="historySyntax">How earlier tool calls and results are shown when no tools are offered now.</param>
        public static string Build(ChatTemplate template, IReadOnlyList<ChatMessage> messages, bool disableThinking,
            ToolPlan? tools = null, ToolSyntax? historySyntax = null)
        {
            var syntax = tools?.Syntax ?? historySyntax;
            var turns = Normalize(messages, syntax);

            if (tools != null)
            {
                tools.Syntax.AddDescription(turns, tools.Syntax.DescribeTools(tools.Tools));
            }

            turns = template.Prepare(turns, new PromptContext(tools != null, disableThinking));

            var prompt = new StringBuilder();
            for (int i = 0; i < turns.Count; i++)
            {
                bool openEnded = i == turns.Count - 1 && turns[i].Role == "assistant";
                template.AppendTurn(prompt, turns[i], openEnded);
                if (openEnded)
                {
                    return prompt.ToString();
                }
            }

            template.AppendGenerationPrompt(prompt, disableThinking);

            var prefill = tools?.Prefill();
            if (prefill != null) prompt.Append(prefill);

            return prompt.ToString();
        }

        /// <summary>
        /// Merges the leading system messages, maps roles the models do not know, renders tool calls and results,
        /// and removes reasoning from history.
        /// </summary>
        private static List<PromptTurn> Normalize(IReadOnlyList<ChatMessage> messages, ToolSyntax? syntax)
        {
            var result = new List<PromptTurn>();
            var system = new List<string>();
            bool leading = true;

            foreach (var message in messages)
            {
                var role = (message.Role ?? "user").Trim().ToLowerInvariant();
                var content = message.Content ?? string.Empty;

                if (role is "system" or "developer")
                {
                    if (leading)
                    {
                        if (!string.IsNullOrWhiteSpace(content)) system.Add(content.Trim());
                        continue;
                    }
                    result.Add(new PromptTurn("system", content));
                    continue;
                }

                leading = false;

                switch (role)
                {
                    case "assistant":
                        {
                            var text = StripThinking(content);
                            if (message.ToolCalls is { Count: > 0 } calls)
                            {
                                var renderer = syntax ?? HermesToolSyntax.Instance;
                                var separator = text.Length == 0 ? string.Empty : renderer.CallSeparator;
                                text = text + separator + renderer.RenderCalls(calls);
                            }
                            result.Add(new PromptTurn("assistant", text));
                            break;
                        }
                    case "tool":
                    case "function":
                        if (syntax != null)
                        {
                            syntax.AddResult(result, message);
                        }
                        else
                        {
                            result.Add(new PromptTurn("user", $"Tool result{(message.Name != null ? $" ({message.Name})" : string.Empty)}:\n{content}"));
                        }
                        break;
                    default:
                        result.Add(new PromptTurn("user", content));
                        break;
                }
            }

            if (system.Count > 0)
            {
                result.Insert(0, new PromptTurn("system", string.Join("\n\n", system)));
            }

            return result;
        }

        /// <summary>
        /// Removes &lt;think&gt; blocks; past reasoning is not shown to the model again.
        /// </summary>
        public static string StripThinking(string content)
        {
            if (!content.Contains(ReasoningParser.ThinkClose, StringComparison.Ordinal)) return content;
            var stripped = ThinkBlock().Replace(content, string.Empty);
            var close = stripped.IndexOf(ReasoningParser.ThinkClose, StringComparison.Ordinal);
            if (close >= 0) stripped = stripped[(close + ReasoningParser.ThinkClose.Length)..];
            return stripped.TrimStart();
        }

        [GeneratedRegex(@"<think>.*?</think>", RegexOptions.Singleline)]
        private static partial Regex ThinkBlock();
    }
}
