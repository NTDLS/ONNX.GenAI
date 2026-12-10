using System.Text;

namespace LocalAI.Server.Inference
{
    /// <summary>
    /// Stops a text stream at the first stop sequence, holding back text that could be the start of one.
    /// </summary>
    public sealed class StopSequenceFilter(IEnumerable<string> stops)
    {
        private readonly string[] _stops = stops.Where(o => !string.IsNullOrEmpty(o)).Distinct().ToArray();
        private readonly StringBuilder _pending = new();

        public bool Stopped { get; private set; }

        public string Push(string text)
        {
            if (Stopped) return string.Empty;
            if (_stops.Length == 0) return text;

            _pending.Append(text);
            var buffer = _pending.ToString();

            int first = -1;
            foreach (var stop in _stops)
            {
                var index = buffer.IndexOf(stop, StringComparison.Ordinal);
                if (index >= 0 && (first < 0 || index < first)) first = index;
            }

            if (first >= 0)
            {
                Stopped = true;
                _pending.Clear();
                return buffer[..first];
            }

            int hold = _stops.Max(o => ReasoningParser.PartialSuffixLength(buffer, o));
            _pending.Clear();
            _pending.Append(buffer[(buffer.Length - hold)..]);
            return buffer[..(buffer.Length - hold)];
        }

        public string Flush()
        {
            var rest = Stopped ? string.Empty : _pending.ToString();
            _pending.Clear();
            return rest;
        }
    }
}
