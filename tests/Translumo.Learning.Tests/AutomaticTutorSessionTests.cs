using System.Drawing;
using Translumo.Infrastructure.Language;
using Translumo.OCR.WindowsOCR;
using Translumo.Processing.TextProcessing;
using Xunit;

namespace Translumo.Learning.Tests;

public class AutomaticTutorSessionTests
{
    private static WindowsOcrLine[] Lines(string text) =>
    [
        new(Languages.French, text, new RectangleF(0, 0, 400, 20)),
    ];

    private static WindowsOcrLine[][] Observation(string text) => [Lines(text)];

    private static AutomaticTutorSession NewSession(List<string> log = null) =>
        new(CancellationToken.None, message => log?.Add(message));

    [Fact]
    public void Block_RequiresTwoObservationsBeforeItIsReady()
    {
        var session = NewSession();

        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        Assert.Null(session.Next(0));

        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        Assert.NotNull(session.Next(0));
    }

    [Fact]
    public void ChangedBlock_StartsANewRequestAfterTwoObservations()
    {
        var session = NewSession();
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        var first = session.Next(0);
        Assert.NotNull(first);
        session.Started(0);
        session.Failed(first, 10, retryable: false, blocksProvider: false, retryAfter: null);

        session.Observe(Observation("Très bien, merci beaucoup."));
        Assert.Null(session.Next(1000));
        session.Observe(Observation("Très bien, merci beaucoup."));
        Assert.NotNull(session.Next(1000));
    }

    [Theory]
    [InlineData("Bonjour à tous", "Bonjour a tous", true)]
    [InlineData("Bonjour", "Bonsoir", false)]
    [InlineData("Bonjour tout le monde !", "Bojour tout le monde !", true)]
    [InlineData("Bonjour tout le monde !", "Bojour tou le monde !", true)]
    [InlineData("Bonjour tout le monde !", "Bojour tou le mond !", false)]
    [InlineData("Il est 12 heures", "Il est 13 heures", false)]
    [InlineData("Il est 12 heures", "Il est 12 heure", true)]
    public void Similar_ToleratesEditsByBlockLengthAndKeepsDigitsExact(string left, string right, bool expected)
    {
        Assert.Equal(expected, AutomaticTutorSession.Similar(left, right));
    }

    private static (AutomaticTutorSession Session, long BaseTime) CompletePreviousRequest(long completedAtOffset, long elapsedMs,
        Action<AutomaticTutorSession, long> complete)
    {
        var session = NewSession();
        const long t0 = 100_000;
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        var block = session.Next(t0);
        Assert.NotNull(block);
        session.Started(t0);
        complete(session, t0 + completedAtOffset);
        session.Failed(block, t0 + completedAtOffset, retryable: false, blocksProvider: false, retryAfter: null);
        session.Observe(Observation("Très bien, merci beaucoup."));
        session.Observe(Observation("Très bien, merci beaucoup."));
        return (session, t0);
    }

    [Fact]
    public void CompletionCooldown_IsHalfTheReplyDuration()
    {
        var (session, t0) = CompletePreviousRequest(2000, 2000, (s, at) => s.Completed(at, 2000));

        Assert.Null(session.Next(t0 + 2000 + 900));
        Assert.NotNull(session.Next(t0 + 2000 + 1050));
    }

    [Fact]
    public void CompletionCooldown_HasA500msFloor()
    {
        var (session, t0) = CompletePreviousRequest(3000, 100, (s, at) => s.Completed(at, 100));

        Assert.Null(session.Next(t0 + 3000 + 450));
        Assert.NotNull(session.Next(t0 + 3000 + 550));
    }

    [Fact]
    public void CompletionCooldown_HasA3000msCeiling()
    {
        var (session, t0) = CompletePreviousRequest(1000, 10_000, (s, at) => s.Completed(at, 10_000));

        Assert.Null(session.Next(t0 + 1000 + 2900));
        Assert.NotNull(session.Next(t0 + 1000 + 3100));
    }

    [Fact]
    public void Completion_LogsItsCooldown()
    {
        var log = new List<string>();
        var session = NewSession(log);
        session.Completed(5000, 2000);

        Assert.Contains(log, line => line.Contains("cooldown 1000 ms"));
    }

    [Fact]
    public void RetryableFailure_WaitsForBackoffThenSettlesAfterThreeFailures()
    {
        var session = NewSession();
        const long t0 = 200_000;
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        var block = session.Next(t0);
        Assert.NotNull(block);
        session.Started(t0);

        session.Failed(block, t0 + 10, retryable: true, blocksProvider: false, retryAfter: null);
        Assert.Null(session.Next(t0 + 600));
        Assert.NotNull(session.Next(t0 + 1100));

        session.Failed(block, t0 + 1100, retryable: true, blocksProvider: false, retryAfter: null);
        session.Failed(block, t0 + 5000, retryable: true, blocksProvider: false, retryAfter: null);
        Assert.Null(session.Next(t0 + 60_000));
    }

    [Fact]
    public void ProviderBlockingFailure_PausesFurtherRequests()
    {
        var session = NewSession();
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        var block = session.Next(0);
        Assert.NotNull(block);
        session.Started(0);
        session.Failed(block, 10, retryable: false, blocksProvider: true, retryAfter: null);
        session.Observe(Observation("Très bien, merci beaucoup."));
        session.Observe(Observation("Très bien, merci beaucoup."));

        Assert.Null(session.Next(100_000));
    }

    [Fact]
    public void ActiveBlock_IsReplacedOnlyAfterTheNewTextIsStable()
    {
        var session = NewSession();
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        session.Observe(Observation("Bonjour, comment allez-vous ?"));
        var active = session.Next(0);
        Assert.NotNull(active);

        session.Observe(Observation("Très bien, merci beaucoup."));
        Assert.False(session.WasReplaced(active));
        session.Observe(Observation("Très bien, merci beaucoup."));
        Assert.True(session.WasReplaced(active));
    }
}
