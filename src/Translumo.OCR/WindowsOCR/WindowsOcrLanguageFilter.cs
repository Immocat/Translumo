using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Translumo.Infrastructure.Language;

namespace Translumo.OCR.WindowsOCR
{
    /// <summary>
    /// Windows OCR recognizers transcribe text in any script they can read (for example, the
    /// Japanese, French, and Spanish recognizers all read English). Keep only lines whose script
    /// and vocabulary clues are plausible for the recognizer that produced them.
    /// </summary>
    internal static class WindowsOcrLanguageFilter
    {
        internal static readonly Regex Kana = new(@"[\p{IsHiragana}\p{IsKatakana}]", RegexOptions.Compiled);
        internal static readonly Regex Han = new(@"\p{IsCJKUnifiedIdeographs}", RegexOptions.Compiled);
        internal static readonly Regex Hangul = new(@"[\p{IsHangulSyllables}\p{IsHangulJamo}]", RegexOptions.Compiled);
        internal static readonly Regex Cyrillic = new(@"\p{IsCyrillic}", RegexOptions.Compiled);
        private static readonly Regex LatinLetter = new(@"[A-Za-z\u00C0-\u017F]", RegexOptions.Compiled);

        // Latin languages share a script, so separate them only when a line carries clues for one of them.
        internal static readonly Dictionary<Languages, Regex> LatinLanguageClues = new()
        {
            [Languages.English] = new(@"\b(?:the|this|that|these|those|with|from|and|have|you|your|is|are|was|were|would|will|their|they|we|our|what|where|when|who|why|how|not|but|for|of|can|could|should|do|does|did|be|been|hello|hi|good|morning|afternoon|evening|night|thank|thanks|please|sorry|yes)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            [Languages.French] = new(@"[œçæàâèêëîïôùûÿ]|\b(?:le|les|une|des|dans|avec|vous|nous|est|sont|cette|pour|bonjour|français|je|tu|il|elle|ils|elles|mon|ma|mes|ton|ta|tes|qui|que|quoi|comment|pourquoi|où|quand|très|bien|merci|salut|oui|suis|êtes|était|être|avoir|fait|faire|pas)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            [Languages.Spanish] = new(@"[ñ¿¡áíóú]|\b(?:el|los|las|una|del|con|para|usted|está|son|hola|español|es|soy|eres|somos|están|estás|estoy|muy|bien|gracias|adiós|por|qué|cómo|dónde|cuándo|porque|pero|también|yo|tú|él|ella|nosotros|ellos|ellas|mi|mis|tu|tus|su|sus|este|esta|esto|ese|esa|eso|hay|tiene|tienen|puede|pueden)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)
        };

        public static bool IsPlausible(Languages language, string text)
        {
            if (string.IsNullOrWhiteSpace(text) || !text.Any(char.IsLetter))
            {
                return true;
            }

            switch (language)
            {
                case Languages.Japanese:
                    return Kana.IsMatch(text) || Han.IsMatch(text);
                case Languages.Chinese:
                    return Han.IsMatch(text);
                case Languages.Korean:
                    return Hangul.IsMatch(text);
                case Languages.Russian:
                    return Cyrillic.IsMatch(text);
                case Languages.English:
                case Languages.French:
                case Languages.Spanish:
                    if (!LatinLetter.IsMatch(text))
                    {
                        return false;
                    }

                    if (LatinLanguageClues[language].IsMatch(text))
                    {
                        return true;
                    }

                    return !LatinLanguageClues.Any(pair => pair.Key != language && pair.Value.IsMatch(text));
                default:
                    return true;
            }
        }
    }
}
