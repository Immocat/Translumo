using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Translumo.Infrastructure.Language;
using Translumo.OCR.WindowsOCR;

namespace Translumo.Processing.TextProcessing
{
    // Owned by the processing service under its tutor lock.
    internal sealed class AutomaticTutorSession(CancellationToken captureToken, Action<string> log = null)
    {
        private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
        private static readonly Regex Digits = new(@"\d+", RegexOptions.Compiled);
        private List<Block> _blocks = [];
        private long _nextRequestAt;
        private bool _providerBlocked;
        private long _cooldownMs = 1000;
        private readonly Action<string> _log = log;

        internal CancellationToken CaptureToken { get; } = captureToken;

        internal void Observe(IEnumerable<WindowsOcrLine[]> observations)
        {
            var current = new List<Block>();
            var previous = _blocks.ToList();
            foreach (var lines in observations)
            {
                var language = lines[0].Language;
                var key = Normalize(lines, language);
                if (key.Length == 0 || key.Length > 1200 ||
                    current.Any(block => block.Language == language && block.Key == key))
                {
                    continue;
                }

                var seen = previous.Find(block => block.Language == language && Similar(block.Key, key));
                if (seen == null)
                {
                    current.Add(new Block(language, key, lines));
                    continue;
                }

                previous.Remove(seen);
                seen.Observations = seen.Missing == 0 || seen.Observations >= 2 ? 2 : 1;
                seen.Missing = 0;
                seen.Lines = lines;
                current.Add(seen);
            }

            foreach (var absent in previous)
            {
                if (++absent.Missing < 2)
                {
                    current.Add(absent);
                }
            }
            _blocks = current;
        }

        internal bool WasReplaced(Block active) =>
            active.Missing >= 2 && _blocks.Any(block => block.Missing == 0 && block.Observations >= 2);

        internal Block Next(long now) => _providerBlocked || now < _nextRequestAt ? null :
            _blocks.Find(block => !block.Settled && block.Missing == 0 && block.Observations >= 2);

        internal void Started(long now) => _nextRequestAt = now + 1000;

        internal void Completed(long now, long elapsedMs)
        {
            // Pace the next automatic request relative to how long the previous reply took.
            _cooldownMs = Math.Clamp(elapsedMs / 2, 500, 3000);
            _nextRequestAt = Math.Max(_nextRequestAt, now + _cooldownMs);
            _log?.Invoke($"request completed in {elapsedMs} ms; cooldown {_cooldownMs} ms");
        }

        internal void Failed(Block block, long now, bool retryable, bool blocksProvider, TimeSpan? retryAfter)
        {
            _providerBlocked |= blocksProvider;
            block.Settled = !retryable || ++block.Failures >= 3;
            if (retryable)
            {
                var minimum = Math.Min(15_000, 1000 << Math.Min(block.Failures - 1, 3));
                _nextRequestAt = Math.Max(_nextRequestAt, now + (long)Math.Max(minimum, retryAfter?.TotalMilliseconds ?? 0));
            }
            _log?.Invoke($"block failed retryable={retryable} blocksProvider={blocksProvider} failures={block.Failures} settled={block.Settled} providerBlocked={_providerBlocked} nextRequestIn={Math.Max(0, _nextRequestAt - now)} ms");
        }

        private static string Normalize(WindowsOcrLine[] lines, Languages language)
        {
            var text = string.Join(" ", lines.Select(line => line.Text)).Normalize(NormalizationForm.FormKC);
            return Spaces.Replace(text, language is Languages.Japanese or Languages.Chinese ? "" : " ").Trim();
        }

        internal static bool Similar(string left, string right)
        {
            if (left == right) return true;
            var length = Math.Max(left.Length, right.Length);
            var shorter = Math.Min(left.Length, right.Length);
            // Longer text tolerates two OCR edits; medium text tolerates one; short text must match exactly.
            var maxEdits = shorter >= 20 ? 2 : shorter >= 12 ? 1 : 0;
            if (maxEdits == 0 || Math.Abs(left.Length - right.Length) > maxEdits ||
                !Digits.Matches(left).Select(match => match.Value).SequenceEqual(Digits.Matches(right).Select(match => match.Value)))
            {
                return false;
            }

            // Banded edit distance, limited to two edits even on long text.
            var width = right.Length + 1;
            var previous = new int[width];
            var current = new int[width];
            for (var j = 0; j < width; j++) previous[j] = j;
            for (var i = 1; i <= left.Length; i++)
            {
                var start = Math.Max(1, i - maxEdits);
                var end = Math.Min(right.Length, i + maxEdits);
                current[start - 1] = start == 1 ? i : maxEdits + 1;
                var min = current[start - 1];
                for (var j = start; j <= end; j++)
                {
                    var replace = previous[j - 1] + (left[i - 1] == right[j - 1] ? 0 : 1);
                    current[j] = Math.Min(replace, Math.Min(previous[j], current[j - 1]) + 1);
                    min = Math.Min(min, current[j]);
                }
                if (min > maxEdits) return false;
                if (end + 1 < width) current[end + 1] = maxEdits + 1;
                (previous, current) = (current, previous);
            }
            return previous[right.Length] <= Math.Min(maxEdits, length / 10);
        }

        internal sealed class Block(Languages language, string key, WindowsOcrLine[] lines)
        {
            internal Languages Language { get; } = language;
            internal string Key { get; } = key;
            internal WindowsOcrLine[] Lines { get; set; } = lines;
            internal int Observations { get; set; } = 1;
            internal int Missing { get; set; }
            internal int Failures { get; set; }
            internal bool Settled { get; set; }
        }
    }
}
