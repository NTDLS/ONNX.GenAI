using System.Text;

namespace LocalAI.Core.Inference
{
    /// <summary>
    /// Splits streamed model output into reasoning (inside &lt;think&gt;...&lt;/think&gt;) and content.
    /// Holds back text that could be the start of a tag, so tags are never split across chunks.
    /// </summary>
    public sealed class ReasoningParser(bool enabled)
    {
        public const string ThinkOpen = "<think>";
        public const string ThinkClose = "</think>";

        private readonly StringBuilder _pending = new();
        private bool _reasoningStarted;
        private bool _contentStarted;

        public ReasoningState State { get; private set; } = enabled ? ReasoningState.Start : ReasoningState.Content;

        /// <summary>True once the reasoning block has been closed (or there was none).</summary>
        public bool ReasoningComplete => State == ReasoningState.Content;

        public (string Reasoning, string Content) Push(string text)
        {
            _pending.Append(text);
            return Process(final: false);
        }

        public (string Reasoning, string Content) Flush() => Process(final: true);

        private (string Reasoning, string Content) Process(bool final)
        {
            var reasoning = new StringBuilder();
            var content = new StringBuilder();

            while (true)
            {
                var buffer = _pending.ToString();

                if (State == ReasoningState.Start)
                {
                    var trimmed = buffer.TrimStart();
                    if (trimmed.StartsWith(ThinkOpen, StringComparison.Ordinal))
                    {
                        State = ReasoningState.Thinking;
                        Reset(trimmed[ThinkOpen.Length..]);
                        continue;
                    }
                    if (!final && (trimmed.Length == 0 || ThinkOpen.StartsWith(trimmed, StringComparison.Ordinal)))
                    {
                        break; //Could still become "<think>".
                    }
                    State = ReasoningState.Content;
                    continue;
                }

                if (State == ReasoningState.Thinking)
                {
                    var close = buffer.IndexOf(ThinkClose, StringComparison.Ordinal);
                    if (close >= 0)
                    {
                        AppendReasoning(reasoning, buffer[..close].TrimEnd());
                        State = ReasoningState.Content;
                        Reset(buffer[(close + ThinkClose.Length)..]);
                        continue;
                    }

                    //Hold back a possible partial "</think>" and trailing white space.
                    int emit = final ? buffer.Length : buffer.Length - PartialSuffixLength(buffer, ThinkClose);
                    var ready = buffer[..emit];
                    var kept = ready.TrimEnd();
                    AppendReasoning(reasoning, kept);
                    Reset(buffer[kept.Length..]);
                    if (final) _pending.Clear();
                    break;
                }

                //Content.
                {
                    var text = buffer;
                    if (!_contentStarted)
                    {
                        text = text.TrimStart();
                        if (text.Length == 0)
                        {
                            _pending.Clear();
                            break;
                        }
                        _contentStarted = true;
                    }
                    content.Append(text);
                    _pending.Clear();
                    break;
                }
            }

            return (reasoning.ToString(), content.ToString());
        }

        private void AppendReasoning(StringBuilder reasoning, string text)
        {
            if (!_reasoningStarted)
            {
                text = text.TrimStart();
                if (text.Length == 0) return;
                _reasoningStarted = true;
            }
            reasoning.Append(text);
        }

        private void Reset(string text)
        {
            _pending.Clear();
            _pending.Append(text);
        }

        /// <summary>
        /// The length of the longest suffix of <paramref name="text"/> that is a prefix of <paramref name="tag"/>.
        /// </summary>
        public static int PartialSuffixLength(string text, string tag)
        {
            for (int length = Math.Min(tag.Length - 1, text.Length); length > 0; length--)
            {
                if (string.CompareOrdinal(text, text.Length - length, tag, 0, length) == 0)
                {
                    return length;
                }
            }
            return 0;
        }
    }
}
