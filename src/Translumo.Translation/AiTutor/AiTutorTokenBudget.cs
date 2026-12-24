using System;

namespace Translumo.Translation.AiTutor
{
    /// <summary>
    /// Sizes the output budget (reasoning tokens included) for one tutor request from the OCR text length.
    /// Measured with DeepSeek-Flash, thinking disabled, and prompt version 3 (no 原文 section) on captures:
    /// 24 chars -> 161 tokens, 46 -> 216, 54 -> 213-288, 255 -> 327-510, 506 -> 434, 915 -> 558-571,
    /// 1422 -> 519-762, about 232 + 0.37 tokens per character on average.
    /// The formula keeps at least about 1.65x headroom over the largest reply seen for a given size
    /// (and about 3x for short phrases), with a floor and a ceiling. Latin text packs more characters
    /// per token, so the same budget is conservative for it.
    /// </summary>
    public static class AiTutorTokenBudget
    {
        public const int MinTokens = 800;
        public const int MaxTokens = 6000;
        private const double BaseTokens = 600;
        private const double TokensPerCharacter = 1.0;

        public static int ForCaptureChars(int captureChars)
        {
            return Math.Clamp((int)Math.Ceiling(BaseTokens + TokensPerCharacter * Math.Max(0, captureChars)),
                MinTokens, MaxTokens);
        }
    }
}
