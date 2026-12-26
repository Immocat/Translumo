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
        private static readonly Regex LatinOrFullwidthLetter = new(@"[A-Za-z\u00C0-\u024F\uFF21-\uFF3A\uFF41-\uFF5A]", RegexOptions.Compiled);

        // Latin languages share a script, so separate them only when a line carries clues for one of them.
        // Shared words (matched by more than one language below, such as "bien" or "venir") cancel out.
        internal static readonly Dictionary<Languages, Regex> LatinLanguageClues = new()
        {
            [Languages.English] = new(@"\b(?:the|this|that|these|those|with|from|and|have|you|your|is|are|was|were|would|will|their|they|we|our|what|where|when|who|why|how|not|but|for|of|can|could|should|do|does|did|be|been|hello|hi|good|morning|afternoon|evening|night|thank|thanks|please|sorry|yes|let's|look|listen|repeat|again|today|tonight|right|wrong|very|well|much|many|some|here|there|now|then|because|also|too|only|just|still|always|never|often|sometimes|every|each|after|before|under|over|between|through|about|into|than|say|tell|read|write|speak|learn|teacher|student|answer|example|word|sentence|book|school|home|work|time|day|week|year|world|life|water|food|friend|family)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            [Languages.French] = new(@"[œçæàâèêëîïôùûÿ]|\b(?:le|les|une|des|dans|avec|vous|nous|est|sont|cette|pour|bonjour|français|je|tu|il|elle|ils|elles|mon|ma|mes|ton|ta|tes|qui|que|quoi|comment|pourquoi|où|quand|très|bien|merci|salut|oui|suis|êtes|était|être|avoir|fait|faire|pas|revoir|voilà|voici|bientôt|appétit|plaît|écoutez|répétez|répéter|regardez|comprenez|comprendre|parlons|parler|disons|dire|apprendre|leçon|exercice|exemple|encore|maintenant|aujourd'hui|demain|toujours|jamais|souvent|beaucoup|aussi|alors|donc|parce|sans|sous|entre|sur|ici|là|garçon|fille|homme|femme|ami|amie|école|maison|travail|temps|jour|nuit|matin|soir|semaine|année|monde|vie|eau|fromage|vin|manger|boire|écrire|lire|écouter|regarder|attendre|prendre|venir|aller|voir|savoir|pouvoir|vouloir|devoir|falloir|étudiant|étudiante|professeur)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            [Languages.Spanish] = new(@"[ñ¿¡áíóú]|\b(?:el|los|las|una|del|con|para|usted|está|son|hola|español|es|soy|eres|somos|están|estás|estoy|muy|bien|gracias|adiós|por|qué|cómo|dónde|cuándo|porque|pero|también|yo|tú|él|ella|nosotros|ellos|ellas|mi|mis|tu|tus|su|sus|este|esta|esto|ese|esa|eso|hay|tiene|tienen|puede|pueden|buenos|buenas|días|tardes|noches|tal|hasta|luego|pronto|mañana|tarde|noche|hoy|ayer|siempre|nunca|mucho|poco|entonces|cuando|donde|amigo|amiga|familia|escuela|casa|trabajo|tiempo|día|semana|año|mundo|vida|agua|comida|comer|beber|hablar|escribir|leer|escuchar|mirar|esperar|entender|comprender|tomar|venir|ir|ver|saber|poder|querer|deber|hacer|decir|dar|poner|salir|llegar|pasar|empezar|terminar|estudiar|aprender|enseñar|lección|ejemplo|ejercicio|pregunta|respuesta|palabra|frase|libro|mesa|silla|puerta|ventana|ciudad|calle|tienda|dinero|profesor|profesora|estudiante|alumno|alumna)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)
        };

        // With Japanese as the only Windows OCR recognizer, the Japanese engine sometimes returns
        // Latin/English text or Latin characters mixed with kanji/kana as garbage. Drop any line
        // that contains Latin letters (including full-width forms) in that configuration.
        internal static bool IsJapaneseOnlyLatinNoise(bool japaneseOnly, Languages language, string text)
        {
            return japaneseOnly && language == Languages.Japanese && LatinOrFullwidthLetter.IsMatch(text);
        }

        internal static bool AcceptRecognizedLine(bool japaneseOnly, Languages language, string text)
        {
            return IsPlausible(language, text) && !IsJapaneseOnlyLatinNoise(japaneseOnly, language, text);
        }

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
