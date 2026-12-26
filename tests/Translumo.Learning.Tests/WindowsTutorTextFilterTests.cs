using System.Drawing;
using Translumo.Infrastructure.Language;
using Translumo.OCR.WindowsOCR;
using Xunit;

namespace Translumo.Learning.Tests;

public class WindowsTutorTextFilterTests
{
    private static readonly HashSet<Languages> AllTargets =
        [Languages.English, Languages.French, Languages.Spanish, Languages.Japanese, Languages.Chinese];

    private static WindowsOcrLine Line(Languages language, string text, float top, float left = 0, float width = 400) =>
        new(language, text, new RectangleF(left, top, width, 20));

    private static (WindowsOcrLine[][] Blocks, List<string> Rejected) Select(
        IEnumerable<WindowsOcrLine> lines, HashSet<Languages> targets = null)
    {
        var rejected = new List<string>();
        var blocks = WindowsTutorTextFilter.SelectBlocks(lines, targets ?? AllTargets, rejected.Add);
        return (blocks, rejected);
    }

    [Theory]
    [InlineData("The menu is très bon.", Languages.English)]
    [InlineData("Let's go!", Languages.English)]
    [InlineData("Good morning!", Languages.English)]
    [InlineData("Bonjour", Languages.French)]
    [InlineData("Bonjour, comment allez-vous ?", Languages.French)]
    [InlineData("Bon appétit !", Languages.French)]
    [InlineData("Très bien, merci", Languages.French)]
    [InlineData("Vous parlez très bien français.", Languages.French)]
    [InlineData("Buenos dias", Languages.Spanish)]
    [InlineData("¿Qué tal?", Languages.Spanish)]
    [InlineData("Muchas gracias", Languages.Spanish)]
    [InlineData("今日はいい天気ですね。", Languages.Japanese)]
    [InlineData("これはテストです", Languages.Japanese)]
    public void WeightedLatinAndScriptIdentification_AcceptsPlausibleLine(string text, Languages expected)
    {
        var (blocks, rejected) = Select([Line(expected, text, 0)]);

        var block = Assert.Single(blocks);
        Assert.All(block, line => Assert.Equal(expected, line.Language));
        Assert.Equal(text, string.Join(" ", block.Select(line => line.Text)));
        Assert.Empty(rejected);
    }

    [Fact]
    public void WeightedLatinIdentification_RejectsTieAsConflict()
    {
        var (blocks, rejected) = Select([Line(Languages.French, "Hello, bonjour !", 0)]);

        Assert.Empty(blocks);
        Assert.Contains("conflict", rejected);
    }

    [Theory]
    [InlineData("Visual Studio Code")]
    [InlineData("Amazon Prime Video")]
    public void WeightedLatinIdentification_RejectsLineWithoutUniqueClues(string text)
    {
        var (blocks, rejected) = Select([Line(Languages.English, text, 0)]);

        Assert.Empty(blocks);
        Assert.Contains("no-clue", rejected);
    }

    [Fact]
    public void KanjiOnlyLine_IsAcceptedAsJapaneseOnlyFromJapaneseRecognizer()
    {
        var (blocks, _) = Select([Line(Languages.Japanese, "学生", 0)], [Languages.Japanese]);

        var block = Assert.Single(blocks);
        Assert.Equal(Languages.Japanese, block[0].Language);
        Assert.Equal("学生", block[0].Text);
    }

    [Fact]
    public void KanjiOnlyLine_StaysAmbiguousFromChineseRecognizerWithBothTargets()
    {
        var (blocks, rejected) = Select([Line(Languages.Chinese, "学生", 0)], [Languages.Japanese, Languages.Chinese]);

        Assert.Empty(blocks);
        Assert.Contains("no-clue", rejected);
    }

    [Fact]
    public void KanjiOnlyLine_IsRejectedWhenJapaneseIsNotATarget()
    {
        var (blocks, rejected) = Select([Line(Languages.Japanese, "学生", 0)], [Languages.Chinese]);

        Assert.Empty(blocks);
        Assert.Contains("not-target", rejected);
    }

    [Fact]
    public void ChineseClues_AreAcceptedAsChinese()
    {
        var (blocks, _) = Select([Line(Languages.Chinese, "这是一个测试", 0)]);

        var block = Assert.Single(blocks);
        Assert.Equal(Languages.Chinese, block[0].Language);
    }

    [Fact]
    public void KanaLine_IsRejectedAsNotTargetWhenFrenchIsTheOnlyTarget()
    {
        var (blocks, rejected) = Select([Line(Languages.Japanese, "これはテストです", 0)], [Languages.French]);

        Assert.Empty(blocks);
        Assert.Contains("not-target", rejected);
    }

    [Theory]
    [InlineData("1:23 / 5:40")]
    [InlineData("HD")]
    [InlineData("A1")]
    [InlineData("Lesson 3")]
    [InlineData("第2課")]
    [InlineData("Watch later")]
    [InlineData("Subscribe")]
    [InlineData("Sous-titres")]
    [InlineData("Suscribirse")]
    [InlineData("字幕")]
    [InlineData("https://example.com")]
    public void NoiseFilter_DropsCommonUiAndPlayerLabels(string text)
    {
        var (blocks, rejected) = Select([Line(Languages.English, text, 0)]);

        Assert.Empty(blocks);
        Assert.Contains("noise", rejected);
    }

    [Theory]
    [InlineData("Good morning!")]
    [InlineData("Bonjour à tous")]
    public void NoiseFilter_KeepsRealSubtitleLines(string text)
    {
        var (blocks, rejected) = Select([Line(Languages.English, text, 0)]);

        Assert.Single(blocks);
        Assert.Empty(rejected);
    }

    [Fact]
    public void NoiseLineBetweenSubtitleLines_BreaksTheBlock()
    {
        var (blocks, rejected) = Select(
        [
            Line(Languages.French, "Bonjour, comment allez-vous", 0),
            Line(Languages.English, "Subscribe", 24),
            Line(Languages.French, "Très bien, merci", 40),
        ]);

        Assert.Equal(2, blocks.Length);
        Assert.Equal("Bonjour, comment allez-vous", string.Join(" ", blocks[0].Select(line => line.Text)));
        Assert.Equal("Très bien, merci", string.Join(" ", blocks[1].Select(line => line.Text)));
        Assert.Contains("noise", rejected);
    }

    [Fact]
    public void AdjacentSubtitleLines_JoinIntoOneBlock()
    {
        var (blocks, _) = Select(
        [
            Line(Languages.French, "Bonjour, comment allez-vous", 0),
            Line(Languages.French, "Très bien, merci", 24),
        ]);

        var block = Assert.Single(blocks);
        Assert.Equal("Bonjour, comment allez-vous Très bien, merci", string.Join(" ", block.Select(line => line.Text)));
    }

    [Fact]
    public void ExerciseChoice_ContinuesTheJapaneseBlock()
    {
        var (blocks, _) = Select(
        [
            Line(Languages.Japanese, "つぎのことばをならべかえて", 0),
            Line(Languages.Japanese, "A. わたし", 24),
        ]);

        var block = Assert.Single(blocks);
        Assert.All(block, line => Assert.Equal(Languages.Japanese, line.Language));
        Assert.Equal("つぎのことばをならべかえて A. わたし", string.Join(" ", block.Select(line => line.Text)));
    }
}
