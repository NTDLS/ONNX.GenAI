using LocalAI.Core.Chat;
using LocalAI.Core.Formats;
using System.Text;

namespace LocalAI.Core.Inference
{
    /// <summary>
    /// Finds tool calls in streamed content. Text outside the tags passes through; complete calls are returned.
    /// Text that looks like a call but cannot be parsed is passed through as content.
    /// A reply that is only a JSON call without the tags (some small models skip them) is also recognized,
    /// but only when it names one of the offered tools; such replies are held back until they end.
    /// </summary>
    public sealed class ToolCallParser
    {
        private readonly string _start;
        private readonly string _end;
        private readonly HashSet<string> _names;
        private readonly StringBuilder _pending = new();
        private bool _inside;
        private bool _candidate;
        private bool _contentStarted;
        //Whether the current call began with the start tag (a prefill for formats without tags does not).
        private bool _tagged = true;

        public List<ToolCall> Calls { get; } = [];

        public ToolCallParser(ToolPlan plan)
        {
            _start = plan.StartTag;
            _end = plan.EndTag;
            _names = [.. plan.Tools.Select(o => o.Function.Name)];

            //A pre-filled reply starts inside a call; the parser sees the prefill as if the model wrote it.
            var prefill = plan.Prefill();
            if (prefill != null)
            {
                _inside = true;
                _tagged = prefill.StartsWith(_start, StringComparison.Ordinal);
                _pending.Append(_tagged ? prefill[_start.Length..] : prefill);
            }
        }

        public (string Content, List<ToolCall> NewCalls) Push(string text)
        {
            _pending.Append(text);
            var content = new StringBuilder();
            var calls = new List<ToolCall>();

            while (true)
            {
                var buffer = _pending.ToString();

                if (_candidate)
                {
                    //A bare JSON reply: wait for the end, unless the tags show up after all.
                    var tagged = buffer.IndexOf(_start, StringComparison.Ordinal);
                    if (tagged < 0) break;
                    _candidate = false;
                    content.Append(buffer[..tagged]);
                    _inside = true;
                    _tagged = true;
                    Reset(buffer[(tagged + _start.Length)..]);
                    continue;
                }

                if (!_inside)
                {
                    if (!_contentStarted && Calls.Count == 0)
                    {
                        var trimmed = buffer.TrimStart();
                        if (trimmed.Length == 0) break;
                        if (trimmed[0] is '{' or '[' || trimmed.StartsWith('`'))
                        {
                            _candidate = true;
                            continue;
                        }
                    }

                    var start = buffer.IndexOf(_start, StringComparison.Ordinal);
                    if (start >= 0)
                    {
                        content.Append(buffer[..start]);
                        _inside = true;
                        _tagged = true;
                        Reset(buffer[(start + _start.Length)..]);
                        continue;
                    }
                    int hold = ReasoningParser.PartialSuffixLength(buffer, _start);
                    content.Append(buffer[..(buffer.Length - hold)]);
                    Reset(buffer[(buffer.Length - hold)..]);
                    break;
                }

                var end = buffer.IndexOf(_end, StringComparison.Ordinal);
                if (end < 0) break;

                var body = buffer[..end];
                var parsed = ToolJson.ParseCalls(body);
                if (IsEmptyList(body))
                {
                    //Some formats write an empty list when no tool fits; that is not content.
                }
                else if (parsed != null)
                {
                    calls.AddRange(parsed);
                    Calls.AddRange(parsed);
                }
                else
                {
                    content.Append(_tagged ? _start : string.Empty).Append(body).Append(_end);
                }
                _inside = false;
                Reset(buffer[(end + _end.Length)..]);
            }

            var result = Calls.Count > 0 ? content.ToString().Trim() : content.ToString();
            if (result.Trim().Length > 0) _contentStarted = true;
            return (result, calls);
        }

        /// <summary>
        /// Ends the stream. A call whose closing tag never came is still parsed when its JSON is complete.
        /// </summary>
        public (string Content, List<ToolCall> NewCalls) Flush()
        {
            var buffer = _pending.ToString();
            _pending.Clear();

            if (_candidate)
            {
                _candidate = false;
                var bare = ToolJson.ParseCalls(buffer, _names);
                if (bare != null)
                {
                    Calls.AddRange(bare);
                    return (string.Empty, bare);
                }
                return (buffer, []);
            }

            if (!_inside) return (buffer, []);

            _inside = false;
            var parsed = ToolJson.ParseCalls(buffer);
            if (parsed != null)
            {
                Calls.AddRange(parsed);
                return (string.Empty, parsed);
            }
            return ((_tagged ? _start : string.Empty) + buffer, []);
        }

        private static bool IsEmptyList(string body) => body.Trim() is "[]";

        private void Reset(string text)
        {
            _pending.Clear();
            _pending.Append(text);
        }
    }
}
