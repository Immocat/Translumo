using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Translumo.Infrastructure.Language;

namespace Translumo.OCR.WindowsOCR
{
    public static class WindowsTutorTextFilter
    {
        private static readonly Regex Noise = new(
            @"^(?:(?:file|edit|view|help|settings|menu|search|home|back|next|play|pause|close|open|options|subtitles|watch later|share|subscribe|like(?:\s*(?:&|and)\s*subscribe)?|autoplay|full screen|fullscreen|theater mode|miniplayer|show more|show less|comments?|description|transcript|chapters?|live|new|hd|4k|1080p|720p|cc|subtitles?/cc|regarder plus tard|partager|s'abonner|abonnez-vous|sous-titres|plein écran|lecture automatique|ver más tarde|compartir|suscribirse|suscríbete|subtítulos|pantalla completa|reproducción automática|accueil|fichier|édition|affichage|aide|paramètres|rechercher|suivant|quitter|archivo|editar|ver|ayuda|ajustes|configuración|buscar|siguiente|cerrar|設定|検索|再生|停止|閉じる|戻る|次へ|後で見る|共有|チャンネル登録|字幕|全画面|自動再生|高評価|登録|菜单|设置|播放|暂停|搜索|关闭|稍后再看|分享|订阅|全屏|自动播放|点赞)(?:\s*[›»…:]?)|https?://\S+|www\.\S+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex Timecode = new(@"^\d{1,2}:\d{2}(?::\d{2})?(?:\s*/\s*\d{1,2}:\d{2}(?::\d{2})?)?$", RegexOptions.Compiled);
        private static readonly Regex AllCapsLabel = new(@"^[A-Z]{1,3}\d?$", RegexOptions.Compiled);
        private static readonly Regex LessonLabel = new(@"^(?:(?:lesson|unit|chapter)\s*\d+|第?\d+[課课回集])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex ChineseClues = new(@"[们这说请么为对简语话还吗没过让该书觉]|(?:我們|你們|這個|請問|沒有|可以嗎)",
            RegexOptions.Compiled);
        private static readonly Regex Choice = new(@"^\s*[（(]?[A-Ha-h0-9１-９][）).．、:]\s*\S", RegexOptions.Compiled);

        public static bool Supports(Languages language) => language is Languages.Chinese or Languages.Japanese or
            Languages.Korean or Languages.Russian or Languages.English or Languages.French or Languages.Spanish;

        public static WindowsOcrLine[][] SelectBlocks(IEnumerable<WindowsOcrLine> lines, IReadOnlySet<Languages> targets)
        {
            return SelectBlocks(lines, targets, null);
        }

        public static WindowsOcrLine[][] SelectBlocks(IEnumerable<WindowsOcrLine> lines, IReadOnlySet<Languages> targets,
            Action<string> onRejected)
        {
            var blocks = new List<WindowsOcrLine[]>();
            var current = new List<WindowsOcrLine>();
            foreach (var line in lines.OrderBy(line => line.Bounds.Top).ThenBy(line => line.Bounds.Left))
            {
                var text = line.Text.Trim();
                var nearby = current.Count > 0 && AreNeighbors(current[^1], line);
                var isChoice = nearby && Choice.IsMatch(text);
                if ((!isChoice && !text.Any(char.IsLetter)) || Noise.IsMatch(text) || Timecode.IsMatch(text) ||
                    AllCapsLabel.IsMatch(text) || LessonLabel.IsMatch(text))
                {
                    // A dropped noise or UI line breaks any block it sits inside.
                    AddBlock();
                    onRejected?.Invoke("noise");
                    continue;
                }

                var language = Identify(text, line.Language, out var conflictingClues);
                if (language == null && !conflictingClues && nearby &&
                    (isChoice || IsContinuation(current[^1], line)))
                {
                    language = current[^1].Language;
                }
                if (language == null || !targets.Contains(language.Value))
                {
                    AddBlock();
                    onRejected?.Invoke(language == null ? (conflictingClues ? "conflict" : "no-clue") : "not-target");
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

        private static Languages? Identify(string text, Languages lineLanguage, out bool conflictingClues)
        {
            conflictingClues = false;
            if (WindowsOcrLanguageFilter.Kana.IsMatch(text)) return Languages.Japanese;
            if (WindowsOcrLanguageFilter.Hangul.IsMatch(text)) return Languages.Korean;
            if (WindowsOcrLanguageFilter.Cyrillic.IsMatch(text)) return Languages.Russian;
            if (WindowsOcrLanguageFilter.Han.IsMatch(text))
            {
                if (ChineseClues.IsMatch(text)) return Languages.Chinese;
                // Kanji-only text is plausible Japanese only when the Japanese recognizer produced it.
                return lineLanguage == Languages.Japanese ? Languages.Japanese : null;
            }

            // Score Latin languages by clue matches that are unique to one language; shared words cancel out.
            var bestLanguage = (Languages?)null;
            var bestScore = 0;
            var secondScore = 0;
            foreach (var pair in WindowsOcrLanguageFilter.LatinLanguageClues)
            {
                var score = 0;
                foreach (Match match in pair.Value.Matches(text))
                {
                    var shared = WindowsOcrLanguageFilter.LatinLanguageClues.Any(other =>
                        other.Key != pair.Key && other.Value.IsMatch(match.Value));
                    if (!shared)
                    {
                        score++;
                    }
                }

                if (score == 0)
                {
                    continue;
                }
                if (score > bestScore)
                {
                    secondScore = bestScore;
                    bestScore = score;
                    bestLanguage = pair.Key;
                }
                else if (score > secondScore)
                {
                    secondScore = score;
                }
            }

            if (bestLanguage == null)
            {
                return null;
            }
            if (bestScore == secondScore)
            {
                conflictingClues = true;
                return null;
            }
            return bestLanguage;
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
