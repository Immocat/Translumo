using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using Translumo.Infrastructure.Language;

namespace Translumo.OCR.WindowsOCR
{
    internal static class WindowsOcrLineMerger
    {
        private static readonly Regex SimplifiedChinese = new(@"[们这习语见话车门书样对让发问间东谢爱从过进给听买卖难吗]", RegexOptions.Compiled);

        public static WindowsOcrLine[] Merge(IEnumerable<WindowsOcrLine> candidates)
        {
            var chosen = new List<WindowsOcrLine>();
            foreach (var candidate in candidates.OrderByDescending(Score))
            {
                if (!chosen.Any(line => OverlapsSameText(line.Bounds, candidate.Bounds)))
                {
                    chosen.Add(candidate);
                }
            }

            // Group nearby baselines before sorting left to right within the row.
            var rows = new List<List<WindowsOcrLine>>();
            foreach (var line in chosen.OrderBy(line => line.Bounds.Top))
            {
                var row = rows.LastOrDefault();
                if (row == null || VerticalOverlap(row[0].Bounds, line.Bounds) <
                    Math.Min(row[0].Bounds.Height, line.Bounds.Height) * 0.5f)
                {
                    row = [];
                    rows.Add(row);
                }
                row.Add(line);
            }
            return rows.SelectMany(row => row.OrderBy(line => line.Bounds.Left)).ToArray();
        }

        private static int Score(WindowsOcrLine line)
        {
            var text = line.Text;
            if (line.Language == Languages.Japanese && WindowsOcrLanguageFilter.Kana.IsMatch(text)
                || line.Language == Languages.Korean && WindowsOcrLanguageFilter.Hangul.IsMatch(text)
                || line.Language == Languages.Russian && WindowsOcrLanguageFilter.Cyrillic.IsMatch(text))
            {
                return 20;
            }

            if (line.Language == Languages.Chinese && SimplifiedChinese.IsMatch(text))
            {
                return 16;
            }

            if (line.Language is Languages.Chinese or Languages.Japanese && WindowsOcrLanguageFilter.Han.IsMatch(text))
            {
                return 12;
            }

            if (WindowsOcrLanguageFilter.LatinLanguageClues.TryGetValue(line.Language, out var clues) &&
                text.Any(character => character is >= 'A' and <= 'z' && char.IsLetter(character)))
            {
                return 5 + Math.Min(5, clues.Matches(text).Count);
            }

            return text.Any(char.IsLetter) ? 1 : 0;
        }

        private static bool OverlapsSameText(RectangleF first, RectangleF second)
        {
            var height = Math.Min(first.Height, second.Height);
            var width = Math.Min(first.Width, second.Width);
            var horizontalOverlap = Math.Min(first.Right, second.Right) - Math.Max(first.Left, second.Left);
            return height > 0 && width > 0 && VerticalOverlap(first, second) >= height * 0.55f &&
                horizontalOverlap >= width * 0.55f;
        }

        private static float VerticalOverlap(RectangleF first, RectangleF second)
        {
            return Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Top, second.Top);
        }
    }
}
