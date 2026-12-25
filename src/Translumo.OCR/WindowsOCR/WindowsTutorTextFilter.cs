using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Translumo.Infrastructure.Language;

namespace Translumo.OCR.WindowsOCR
{
    public static class WindowsTutorTextFilter
    {
        private static readonly Regex Chrome = new(
            @"^(?:(?:file|edit|view|help|settings|menu|search|home|back|next|play|pause|close|open|options|subtitles|accueil|fichier|édition|affichage|aide|paramètres|rechercher|suivant|quitter|archivo|editar|ver|ayuda|ajustes|configuración|buscar|siguiente|cerrar|設定|検索|再生|停止|閉じる|戻る|次へ|菜单|设置|播放|暂停|搜索|关闭)(?:\s*[›»…:]?)|https?://\S+|www\.\S+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex ChineseClues = new(@"[们这说请么为对简语话还吗没过让该书觉]|(?:我們|你們|這個|請問|沒有|可以嗎)",
            RegexOptions.Compiled);
        private static readonly Regex Choice = new(@"^\s*[（(]?[A-Ha-h0-9１-９][）).．、:]\s*\S", RegexOptions.Compiled);

        public static bool Supports(Languages language) => language is Languages.Chinese or Languages.Japanese or
            Languages.Korean or Languages.Russian or Languages.English or Languages.French or Languages.Spanish;

        public static WindowsOcrLine[][] SelectBlocks(IEnumerable<WindowsOcrLine> lines, IReadOnlySet<Languages> targets)
        {
            var blocks = new List<WindowsOcrLine[]>();
            var current = new List<WindowsOcrLine>();
            foreach (var line in lines.OrderBy(line => line.Bounds.Top).ThenBy(line => line.Bounds.Left))
            {
                var text = line.Text.Trim();
                var nearby = current.Count > 0 && AreNeighbors(current[^1], line);
                var isChoice = nearby && Choice.IsMatch(text);
                if ((!isChoice && !text.Any(char.IsLetter)) || Chrome.IsMatch(text))
                {
                    continue;
                }

                var language = Identify(text, out var conflictingClues);
                if (language == null && !conflictingClues && nearby &&
                    (isChoice || IsContinuation(current[^1], line)))
                {
                    language = current[^1].Language;
                }
                if (language == null || !targets.Contains(language.Value))
                {
                    AddBlock();
                    continue;
                }
                if (!nearby || current[^1].Language != language || current.Count == 8)
                {
                    AddBlock();
                }

                current.Add(line with { Language = language.Value });
            }
            AddBlock();
            return blocks.ToArray();

            void AddBlock()
            {
                if (current.Count > 0)
                {
                    blocks.Add(current.ToArray());
                    current.Clear();
                }
            }
        }

        private static Languages? Identify(string text, out bool conflictingClues)
        {
            conflictingClues = false;
            if (WindowsOcrLanguageFilter.Kana.IsMatch(text)) return Languages.Japanese;
            if (WindowsOcrLanguageFilter.Hangul.IsMatch(text)) return Languages.Korean;
            if (WindowsOcrLanguageFilter.Cyrillic.IsMatch(text)) return Languages.Russian;
            if (WindowsOcrLanguageFilter.Han.IsMatch(text))
            {
                return ChineseClues.IsMatch(text) ? Languages.Chinese : null;
            }

            // Shared words such as "bien" cannot establish French or Spanish by themselves.
            var clues = WindowsOcrLanguageFilter.LatinLanguageClues
                .SelectMany(pair => pair.Value.Matches(text).Select(match => (pair.Key, match.Value)))
                .GroupBy(clue => clue.Value, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.Select(clue => clue.Key).Distinct().ToArray())
                .Where(languages => languages.Length == 1)
                .Select(languages => languages[0])
                .Distinct()
                .Take(2)
                .ToArray();
            conflictingClues = clues.Length > 1;
            return clues.Length == 1 ? clues[0] : null;
        }

        private static bool AreNeighbors(WindowsOcrLine previous, WindowsOcrLine next)
        {
            var a = previous.Bounds;
            var b = next.Bounds;
            var height = Math.Max(a.Height, b.Height);
            var overlap = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
            return b.Top >= a.Top + a.Height / 2 && b.Top - a.Bottom <= height &&
                (overlap >= Math.Min(a.Width, b.Width) / 3 || Math.Abs(a.Left - b.Left) <= height);
        }

        private static bool IsContinuation(WindowsOcrLine previous, WindowsOcrLine next)
        {
            var end = previous.Text.TrimEnd()[^1];
            return previous.Language == next.Language && ".!?。！？:：".IndexOf(end) < 0 &&
                next.Text.Count(char.IsLetter) >= 4 &&
                (previous.Language is Languages.Japanese or Languages.Chinese ||
                    char.IsLower(next.Text.TrimStart()[0]));
        }
    }
}
