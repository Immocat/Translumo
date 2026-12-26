using Translumo.Infrastructure.Language;
using Translumo.OCR.WindowsOCR;
using Xunit;

namespace Translumo.Learning.Tests;

public class WindowsOcrLanguageFilterTests
{
    [Theory]
    [InlineData(true, Languages.Japanese, "II commence a pleuvoir", false)]
    [InlineData(true, Languages.Japanese, "これは Apple です", false)]
    [InlineData(true, Languages.Japanese, "ＡＢＣテスト", false)]
    [InlineData(true, Languages.Japanese, "今日はいい天気ですね。", true)]
    [InlineData(true, Languages.Japanese, "学生", true)]
    [InlineData(false, Languages.Japanese, "これは Apple です", true)]
    [InlineData(false, Languages.Japanese, "The quick brown fox", false)]
    [InlineData(false, Languages.Japanese, "ラ日はいい天気ですね。", true)]
    public void AcceptRecognizedLine_JapaneseOnlyDropsLinesContainingLatinLetters(
        bool japaneseOnly, Languages language, string text, bool expected)
    {
        Assert.Equal(expected, WindowsOcrLanguageFilter.AcceptRecognizedLine(japaneseOnly, language, text));
    }

    [Theory]
    [InlineData(true, Languages.Japanese, "カタカナとEnglishの混在", true)]
    [InlineData(true, Languages.Japanese, "漢字のみ", false)]
    [InlineData(true, Languages.Japanese, "café テスト", true)]
    [InlineData(false, Languages.Japanese, "Bonjour, tout le monde", false)]
    public void IsJapaneseOnlyLatinNoise_DetectsLatinLettersOnlyInJapaneseOnlyMode(
        bool japaneseOnly, Languages language, string text, bool expected)
    {
        Assert.Equal(expected, WindowsOcrLanguageFilter.IsJapaneseOnlyLatinNoise(japaneseOnly, language, text));
    }
}
