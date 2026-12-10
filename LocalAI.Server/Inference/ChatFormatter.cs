using LocalAI.Server.Data.Models;
using LocalAI.Server.OpenAi;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalAI.Server.Inference
{
    /// <summary>
    /// Turns chat messages into the prompt format each model family was trained with.
    /// </summary>
    public static partial class ChatFormatter
    {
        public const string ThinkOpen = "<think>";
        public const string ThinkClose = "</think>";

        /// <summary>
        /// Text that must never appear in a completion; generation stops if the model emits it.
        /// </summary>
        public static IReadOnlyList<string> SafetyStops(ChatFormat format) => format switch
        {
            ChatFormat.ChatML => ["<|im_end|>", "<|im_start|>", "<|endoftext|>"],
            _ => ["<|end|>", "<|user|>", "<|assistant|>", "<|system|>", "<|endoftext|>"]
        };

        /// <summary>
        /// Builds the prompt. When the last message is from the assistant it is left open so the model continues it.
        /// </summary>
        /// <param name="disableThinking">For models that can toggle reasoning: pre-fill an empty thinking block.</param>
        /// <param name="tools">The tools offered to the model, if any.</param>
        public static string Format(ChatFormat format, IReadOnlyList<ChatMessage> messages, bool disableThinking,
            ToolPlan? tools = null, ToolFormat historyToolFormat = ToolFormat.None)
        {
            var toolFormat = tools?.Format ?? historyToolFormat;
            var turns = Normalize(messages, toolFormat);

            if (tools != null)
            {
                var description = ToolSyntax.DescribeTools(tools.Format, tools.Tools);
                if (turns.Count > 0 && turns[0].Role == "system")
                {
                    var joiner = tools.Format == ToolFormat.Phi4 ? string.Empty : "\n\n";
                    turns[0] = ("system", turns[0].Content + joiner + description);
                }
                else
                {
                    turns.Insert(0, ("system", description));
                }
            }

            var prompt = new StringBuilder();

            for (int i = 0; i < turns.Count; i++)
            {
                var (role, content) = turns[i];
                bool openEnded = i == turns.Count - 1 && role == "assistant";

                switch (format)
                {
                    case ChatFormat.ChatML:
                        prompt.Append("<|im_start|>").Append(role).Append('\n').Append(content);
                        if (!openEnded) prompt.Append("<|im_end|>\n");
                        break;
                    case ChatFormat.Phi3:
                        prompt.Append("<|").Append(role).Append("|>\n").Append(content);
                        if (!openEnded) prompt.Append("<|end|>\n");
                        break;
                    case ChatFormat.Phi4:
                        prompt.Append("<|").Append(role).Append("|>").Append(content);
                        if (!openEnded) prompt.Append("<|end|>");
                        break;
                }

                if (openEnded)
                {
                    return prompt.ToString();
                }
            }

            switch (format)
            {
                case ChatFormat.ChatML:
                    prompt.Append("<|im_start|>assistant\n");
                    if (disableThinking) prompt.Append("<think>\n\n</think>\n\n");
                    break;
                case ChatFormat.Phi3:
                    prompt.Append("<|assistant|>\n");
                    break;
                case ChatFormat.Phi4:
                    prompt.Append("<|assistant|>");
                    if (disableThinking) prompt.Append("<think>\n\n</think>\n\n");
                    break;
            }

            var prefill = tools?.Prefill();
            if (prefill != null) prompt.Append(prefill);

            return prompt.ToString();
        }

        /// <summary>
        /// Merges the leading system messages, maps roles the models do not know, renders tool calls and results,
        /// and removes reasoning from history.
        /// </summary>
        private static List<(string Role, string Content)> Normalize(IReadOnlyList<ChatMessage> messages, ToolFormat toolFormat)
        {
            var result = new List<(string Role, string Content)>();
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
                    result.Add(("system", content));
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
                                var rendered = ToolSyntax.RenderCalls(toolFormat == ToolFormat.None ? ToolFormat.Hermes : toolFormat, calls);
                                var separator = toolFormat == ToolFormat.Phi4 || text.Length == 0 ? string.Empty : "\n";
                                text = text + separator + rendered;
                            }
                            result.Add(("assistant", text));
                            break;
                        }
                    case "tool":
                    case "function":
                        if (toolFormat == ToolFormat.Phi4)
                        {
                            result.Add(("tool_response", content));
                        }
                        else if (toolFormat == ToolFormat.Hermes)
                        {
                            //Consecutive tool results share one user turn.
                            var response = $"<tool_response>\n{content}\n</tool_response>";
                            if (result.Count > 0 && result[^1].Role == "user" && result[^1].Content.EndsWith("</tool_response>", StringComparison.Ordinal))
                            {
                                result[^1] = ("user", result[^1].Content + "\n" + response);
                            }
                            else
                            {
                                result.Add(("user", response));
                            }
                        }
                        else
                        {
                            result.Add(("user", $"Tool result{(message.Name != null ? $" ({message.Name})" : string.Empty)}:\n{content}"));
                        }
                        break;
                    default:
                        result.Add(("user", content));
                        break;
                }
            }

            if (system.Count > 0)
            {
                result.Insert(0, ("system", string.Join("\n\n", system)));
            }

            return result;
        }

        /// <summary>
        /// Removes &lt;think&gt; blocks; past reasoning is not shown to the model again.
        /// </summary>
        public static string StripThinking(string content)
        {
            if (!content.Contains(ThinkClose, StringComparison.Ordinal)) return content;
            var stripped = ThinkBlock().Replace(content, string.Empty);
            var close = stripped.IndexOf(ThinkClose, StringComparison.Ordinal);
            if (close >= 0) stripped = stripped[(close + ThinkClose.Length)..];
            return stripped.TrimStart();
        }

        [GeneratedRegex(@"<think>.*?</think>", RegexOptions.Singleline)]
        private static partial Regex ThinkBlock();
    }
}
