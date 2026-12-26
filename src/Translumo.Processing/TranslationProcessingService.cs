using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using OpenCvSharp;
using Translumo.Infrastructure;
using Translumo.Infrastructure.Collections;
using Translumo.OCR;
using Translumo.OCR.Configuration;
using Translumo.OCR.WindowsOCR;
using Translumo.Infrastructure.Language;
using Translumo.Processing.Configuration;
using Translumo.Processing.Exceptions;
using Translumo.Processing.Interfaces;
using Translumo.Processing.TextProcessing;
using Translumo.Translation;
using Translumo.Translation.AiTutor;
using Translumo.Translation.Configuration;
using Translumo.Translation.Exceptions;
using Translumo.TTS;
using Translumo.TTS.Engines;

namespace Translumo.Processing
{

    public class TranslationProcessingService : IProcessingService, IDisposable
    {
        public bool IsStarted => !_ctSource?.IsCancellationRequested ?? false;

        private readonly ICapturerFactory _capturerFactory;
        private readonly IChatTextMediator _chatTextMediator;
        private readonly OcrEnginesFactory _enginesFactory;
        private readonly TranslatorFactory _translatorFactory;
        private readonly TtsFactory _ttsFactory;
        private readonly TtsConfiguration _ttsConfiguration;
        private readonly TextDetectionProvider _textProvider;
        private readonly TextResultCacheService _textResultCacheService;
        private readonly ILogger _logger;
        private readonly AiTutorClient _tutorClient;
        private readonly object _obj = new object();
        private readonly object _ttsLock = new object();
        private readonly object _tutorLock = new object();
        private readonly LimitedDictionary<(AiTutorModel Choice, Uri Endpoint, string Model, string PromptVersion, string Capture), AiTutorAnswer>
            _tutorCache = new(20, null);
        private TutorRequest _tutorRequest;
        private AutomaticTutorSession _automaticTutor;
        private string _lastAutomaticFrameSignature;
        private Task _automaticTutorWork;
        private const int TutorRenderIntervalMs = 80;

        private ITTSEngine _ttsEngine;
        private volatile IOCREngine[] _engines;
        private volatile ITranslator _translator;
        private volatile WindowsOcrSession _windowsOcr;
        private TranslationConfiguration _translationConfiguration;
        private OcrGeneralConfiguration _ocrGeneralConfiguration;
        private TextProcessingConfiguration _textProcessingConfiguration;

        private CancellationTokenSource _ctSource;
        private IScreenCapturer _capturer;
        private IScreenCapturer _onceTimeCapturer;

        private long _lastTranslatedTextTicks;

        private const float MIN_SCORE_THRESHOLD = 2.1f;
        
        public TranslationProcessingService(ICapturerFactory capturerFactory, IChatTextMediator chatTextMediator, OcrEnginesFactory ocrEnginesFactory,
            TranslatorFactory translationFactory, TtsFactory ttsFactory, TtsConfiguration ttsConfiguration,
            TextDetectionProvider textProvider, TranslationConfiguration translationConfiguration, OcrGeneralConfiguration ocrConfiguration, 
            TextResultCacheService textResultCacheService, TextProcessingConfiguration textConfiguration,
            AiTutorClient tutorClient, ILogger<TranslationProcessingService> logger)
        {
            _logger = logger;
            _tutorClient = tutorClient;
            _chatTextMediator = chatTextMediator;
            _capturerFactory = capturerFactory;
            _translationConfiguration = translationConfiguration;
            _ocrGeneralConfiguration = ocrConfiguration;
            _enginesFactory = ocrEnginesFactory;
            _textProvider = textProvider;
            _textResultCacheService = textResultCacheService;
            _translatorFactory = translationFactory;
            _ttsFactory = ttsFactory;
            _ttsConfiguration = ttsConfiguration;
            _ttsEngine = ttsFactory.CreateTtsEngine(ttsConfiguration);
            _textProcessingConfiguration = textConfiguration;
            ConfigureOcr();

            _translationConfiguration.PropertyChanged += TranslationConfigurationOnPropertyChanged;
            _ocrGeneralConfiguration.PropertyChanged += OcrGeneralConfigurationOnPropertyChanged;
            _ttsConfiguration.PropertyChanged += TtsConfigurationOnPropertyChanged;
        }

        public void StartProcessing()
        {
            if (IsStarted)
            {
                return;
            }

            var automatic = _translationConfiguration.UseAiTutorForContinuousCapture;
            var windowsOcr = _windowsOcr;
            if (automatic && (windowsOcr == null ||
                !windowsOcr.Recognizer.AvailableLanguages.Intersect(_translationConfiguration.AutomaticTutorTargetLanguages)
                    .Any(WindowsTutorTextFilter.Supports)))
            {
                _chatTextMediator.SendText("Automatic AI Tutor needs at least one target language enabled and installed in Windows OCR.",
                    TextTypes.Info);
                return;
            }
            if (!CanProcess())
            {
                return;
            }

            _lastTranslatedTextTicks = DateTime.UtcNow.Ticks;
            _ctSource = new CancellationTokenSource();
            var token = _ctSource.Token;
            Task.Factory.StartNew(() => TranslateInternal(token));

            _chatTextMediator.SendText(automatic ? "Automatic AI Tutor started" : "Translation started", TextTypes.Info);
        }

        public void ProcessOnce(RectangleF captureArea)
        {
            CancelTutorRequest();
            if (!CanProcess())
            {
                return;
            }

            if (_translationConfiguration.UseAiTutorForOneShot && _windowsOcr != null)
            {
                lock (_tutorLock)
                {
                    CancelTutorRequest();
                    var request = _tutorRequest = new TutorRequest();
                    var choice = _translationConfiguration.TutorModel;
                    _ = Task.Run(() => ExplainCaptureAsync(captureArea, choice, request));
                }
                return;
            }

            Task.Factory.StartNew(() => TranslateOnceInternal(captureArea));
        }

        public void StopProcessing()
        {
            _ctSource?.Cancel();
            ResetAutomaticTutor();

            _chatTextMediator.SendText(_translationConfiguration.UseAiTutorForContinuousCapture ?
                "Automatic AI Tutor stopped" : "Translation finished", TextTypes.Info);
        }

        private void TranslateInternal(CancellationToken cancellationToken)
        {
            const int MAX_TRANSLATE_TASK_POOL = 4;
            const int SEQUENTIAL_DIFF_LETTERS = 3;

            IOCREngine[] appliedEngines = null;
            IOCREngine primaryOcr = null;
            IOCREngine[] otherOcr = null;
            Task<TextDetectionResult>[] detectedResults = null;
            var activeTranslationTasks = new List<Task>();
            WindowsOcrSession observedWindowsSession = null;
            WindowsOcrTranslationCache.FrameKey? observedWindowsFrame = null;
            var publishedWindowsFrame = false;
            Mat cachedImg = null;
            Guid iterationId;
            IterationType lastIterationType = IterationType.None;
            bool sequentialText = false;
            int clearTextDelayMs = _textProcessingConfiguration.AutoClearTexts
                ? (int)_textProcessingConfiguration.AutoClearTextsDelayMs * -1
                : int.MaxValue * -1;

            TextDetectionResult GetSecondaryCheckText(byte[] screen)
            {
                Mat grayScaleScreen = ImageHelper.ToGrayScale(screen);
                if (cachedImg != null)
                {
                    var unitedScreen = ImageHelper.UnionImages(cachedImg, grayScaleScreen);

                    cachedImg?.Dispose();
                    cachedImg = grayScaleScreen;

                    return _textProvider.GetText(primaryOcr, unitedScreen);
                }

                cachedImg = grayScaleScreen;

                return null;
            }

            bool EnginesEnsureActual()
            {
                var actualEngines = _engines;
                if (!ReferenceEquals(actualEngines, appliedEngines))
                {
                    appliedEngines = actualEngines;
                    primaryOcr = actualEngines.OrderByDescending(e => e.PrimaryPriority).FirstOrDefault();
                    otherOcr = primaryOcr == null
                        ? Array.Empty<IOCREngine>()
                        : actualEngines.Except(new[] { primaryOcr }).ToArray();
                    detectedResults = new Task<TextDetectionResult>[otherOcr.Length + 1];
                    cachedImg?.Dispose();
                    cachedImg = null;
                }

                return primaryOcr != null;
            }

            void CapturerEnsureInitialized()
            {
                lock (_obj)
                {
                    if (_capturer == null)
                    {
                        _capturer = _capturerFactory.CreateCapturer(false);
                        if (_capturer == null)
                        {
                            _chatTextMediator.SendText("Failed to initialize capturer. Please check logs for details", false);
                            _ctSource.Cancel();
                        }
                    }
                }
            }

            CapturerEnsureInitialized();
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    Thread.Sleep(GetIterationDelayMs(lastIterationType, sequentialText));
                    lock (_obj)
                    {
                        var windowsOcr = _windowsOcr;
                        var automatic = _translationConfiguration.UseAiTutorForContinuousCapture;
                        if (automatic && windowsOcr == null)
                        {
                            lastIterationType = IterationType.Full;
                            continue;
                        }
                        if (windowsOcr == null ? !EnginesEnsureActual() : windowsOcr.Recognizer.AvailableLanguages.Count == 0)
                        {
                            lastIterationType = IterationType.Short;
                            continue;
                        }

                        if (!automatic &&
                            Interlocked.Read(ref _lastTranslatedTextTicks) < DateTime.UtcNow.AddMilliseconds(clearTextDelayMs).Ticks
                            && !cancellationToken.IsCancellationRequested)
                        {
                            _chatTextMediator.ClearTexts();
                        }

                        _textResultCacheService.EndIteration();

                        var faultedTask = activeTranslationTasks.FirstOrDefault(t => t.IsFaulted);
                        activeTranslationTasks.RemoveAll(task => task.IsCompleted);
                        if (faultedTask != null)
                        {
                            throw faultedTask.Exception.InnerException;
                        }

                        if (windowsOcr == null && activeTranslationTasks.Count >= MAX_TRANSLATE_TASK_POOL)
                        {
                            continue;
                        }

                        byte[] screenshot = _capturer.CaptureScreen();
                        if (windowsOcr != null)
                        {
                            var lines = windowsOcr.Recognizer.Recognize(screenshot, cancellationToken);
                            var original = ShowWindowsOcrText(lines);
                            lastIterationType = IterationType.Full;
                            if (automatic)
                            {
                                ObserveAutomaticTutor(windowsOcr, lines, cancellationToken);
                                continue;
                            }
                            WindowsOcrTranslationCache.FrameKey? frame = lines.Length == 0
                                ? null
                                : GetWindowsFrameKey(lines, original);
                            if (!ReferenceEquals(observedWindowsSession, windowsOcr) || observedWindowsFrame != frame)
                            {
                                observedWindowsSession = windowsOcr;
                                observedWindowsFrame = frame;
                                publishedWindowsFrame = false;
                            }
                            if (frame.HasValue && !publishedWindowsFrame)
                            {
                                var key = frame.Value;
                                var request = windowsOcr.TranslationCache.GetOrStart(key,
                                    () => TranslateWindowsTextAsync(windowsOcr, lines, key.KeepFormatting));
                                // Only publish a result for the frame that is on screen now.
                                if (request?.IsCompletedSuccessfully == true && !string.IsNullOrWhiteSpace(request.Result))
                                {
                                    publishedWindowsFrame = true;
                                    ShowTranslation(original, request.Result);
                                }
                            }
                            continue;
                        }

                        var primaryDetected = _textProvider.GetText(primaryOcr, screenshot);
                        lastIterationType = IterationType.Short;
                        if (primaryDetected.ValidityScore == 0)
                        {
                            _chatTextMediator.SendOcrText(primaryDetected.RawText);
                            continue;
                        }

                        if (_textResultCacheService.IsCached(primaryDetected.Text, sequentialText))
                        {
                            continue;
                        }

                        if (primaryOcr.SecondaryPrimaryCheck)
                        {
                            var res = GetSecondaryCheckText(screenshot);
                            if (res != null && _textResultCacheService.IsCached(res.Text, false))
                            {
                                if (primaryDetected.Text.Length - res.Text.Length > SEQUENTIAL_DIFF_LETTERS)
                                {
                                    sequentialText = true;
                                }

                                continue;
                            }
                        }

                        for (var i = 0; i < otherOcr.Length; i++)
                        {
                            detectedResults[i] = _textProvider.GetTextAsync(otherOcr[i], screenshot);
                        }

                        detectedResults[^1] = Task.FromResult(primaryDetected);
                        lastIterationType = IterationType.Full;
                        Task.WaitAll(detectedResults);

                        TextDetectionResult bestDetected = GetBestDetectionResult(detectedResults, 3);
                        _chatTextMediator.SendOcrText(bestDetected.RawText);
                        if (bestDetected.ValidityScore <= MIN_SCORE_THRESHOLD)
                        {
                            sequentialText = false;
                            continue;
                        }

                        if (_textResultCacheService.IsCached(bestDetected.Text, bestDetected.ValidityScore, sequentialText, 
                                bestDetected.Language.Asian, out iterationId))
                        {
                            sequentialText = false;
                            continue;
                        }

                        sequentialText = false;
                        //resultLogger.LogResults(detectedResults.Select(res => res.Result), screenshot);
                        activeTranslationTasks.Add(TranslateTextAsync(bestDetected.Text, iterationId));
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (CaptureException ex)
                {
                    if (lastIterationType == IterationType.None)
                    {
                        _chatTextMediator.SendText($"Failed to capture screen ({ex.Message})", false);
                        lastIterationType = IterationType.Short;
                    }

                    _logger.LogError(ex, $"Screen capture failed (code: {ex.ErrorCode})");
                    
                    _capturer.Dispose();
                    _capturer = null;
                    CapturerEnsureInitialized();
                }
                catch (TranslationException ex)
                {
                    _chatTextMediator.SendText(ex.Message, false);
                }
                catch (AggregateException ex) when (ex.InnerException is TextDetectionException innerEx)
                {
                    _chatTextMediator.SendText($"Text detection is failed ({innerEx.SourceOCREngineType.Name})", false);
                    _logger.LogError(ex, $"Unexpected error during text detection ({innerEx.SourceOCREngineType})");
                }
                catch (Exception ex)
                {
                    _chatTextMediator.SendText($"Processing failed: {ex.Message}", false);
                    _logger.LogError(ex, $"Processing iteration failed due to unknown error");
                }
            }
            _textResultCacheService.Reset();
            _logger.LogTrace("Translation finished");
        }

        private void TranslateOnceInternal(RectangleF captureArea)
        {
            const int TRANSLATION_TIMEOUT_MS = 10000;

            try
            {
                Task translationTask;
                lock (_obj)
                {
                    byte[] screenshot = CaptureOnce(captureArea);
                    var windowsOcr = _windowsOcr;
                    if (windowsOcr != null)
                    {
                        var lines = windowsOcr.Recognizer.Recognize(screenshot);
                        var original = ShowWindowsOcrText(lines);
                        translationTask = lines.Length == 0
                            ? Task.CompletedTask
                            : ShowOneShotWindowsTranslationAsync(windowsOcr, lines, GetWindowsFrameKey(lines, original));
                    }
                    else
                    {
                        var taskResults = _engines.Select(engine => _textProvider.GetTextAsync(engine, screenshot)).ToArray();
                        if (taskResults.Length == 0)
                        {
                            return;
                        }

                        Task.WaitAll(taskResults);
                        TextDetectionResult bestDetected = GetBestDetectionResult(taskResults, 3);
                        _chatTextMediator.SendOcrText(bestDetected.RawText);
                        translationTask = TranslateTextAsync(bestDetected.Text, Guid.NewGuid());
                    }
                }

                translationTask.Wait(TRANSLATION_TIMEOUT_MS);
            }
            catch (CaptureException ex)
            {
                _chatTextMediator.SendText($"Failed to capture screen ({ex.Message})", false);
                _logger.LogError(ex, $"Screen capture failed (code: {ex.ErrorCode})");
            }
            catch (AggregateException ex) when (ex.InnerException is TextDetectionException innerEx)
            {
                _chatTextMediator.SendText($"Text detection is failed ({innerEx.SourceOCREngineType.Name})", false);
                _logger.LogError(ex, $"Unexpected error during text detection ({innerEx.SourceOCREngineType})");
            }
            catch (Exception ex)
            {
                _chatTextMediator.SendText($"Processing failed: {ex.Message}", false);
                _logger.LogError(ex, $"Processing iteration failed due to unknown error");
            }
        }

        private byte[] CaptureOnce(RectangleF captureArea)
        {
            _onceTimeCapturer ??= _capturerFactory.CreateCapturer(true);
            if (_onceTimeCapturer == null)
            {
                throw new CaptureException("Failed to initialize the one-shot screen capturer.");
            }

            return _onceTimeCapturer.CaptureScreen(captureArea);
        }

        private void ObserveAutomaticTutor(WindowsOcrSession windowsOcr, WindowsOcrLine[] lines, CancellationToken token)
        {
            lock (_tutorLock)
            {
                if (token.IsCancellationRequested || !_translationConfiguration.UseAiTutorForContinuousCapture)
                {
                    return;
                }

                var session = _automaticTutor;
                if (session == null || session.CaptureToken != token)
                {
                    session = _automaticTutor = new AutomaticTutorSession(token,
                        message => _logger.LogDebug("Automatic tutor: {Event}", message));
                    _lastAutomaticFrameSignature = null;
                    _logger.LogDebug("Automatic tutor: session started");
                }
                var targets = windowsOcr.Recognizer.AvailableLanguages
                    .Intersect(_translationConfiguration.AutomaticTutorTargetLanguages)
                    .Where(WindowsTutorTextFilter.Supports)
                    .ToHashSet();
                var rejected = new Dictionary<string, int>();
                var blocks = WindowsTutorTextFilter.SelectBlocks(lines, targets,
                    reason => rejected[reason] = rejected.GetValueOrDefault(reason) + 1);
                var signature = string.Join("|", lines.Select(line => $"{line.Language}:{line.Text}"));
                if (!string.Equals(signature, _lastAutomaticFrameSignature, StringComparison.Ordinal))
                {
                    _lastAutomaticFrameSignature = signature;
                    _logger.LogDebug("Automatic tutor frame: lines={Lines} accepted=[{Accepted}] rejected=[{Rejected}]",
                        lines.Length,
                        string.Join(", ", blocks.Select(block =>
                            $"{block[0].Language}:{block.Sum(line => line.Text.Length)}c/{block.Length}l")),
                        string.Join(", ", rejected.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}")));
                }
                session.Observe(blocks);
                if (_tutorRequest?.AutomaticBlock is { } active && session.WasReplaced(active))
                {
                    _logger.LogDebug("Automatic tutor: block superseded language={Language} chars={Chars}",
                        active.Language, active.Key.Length);
                    CancelTutorRequest();
                }

                var now = Environment.TickCount64;
                if (_tutorRequest != null || _automaticTutorWork is { IsCompleted: false } ||
                    session.Next(now) is not { } block)
                {
                    return;
                }
                var request = _tutorRequest = new TutorRequest { AutomaticSession = session, AutomaticBlock = block };
                var accepted = block.Lines;
                var choice = _translationConfiguration.TutorModel;
                session.Started(now);
                _logger.LogDebug("Automatic tutor: request start language={Language} chars={Chars} lines={Lines} observations={Observations}",
                    block.Language, block.Key.Length, block.Lines.Length, block.Observations);
                _automaticTutorWork = Task.Run(() => ExplainCaptureAsync(default, choice, request, accepted));
            }
        }

        private void ResetAutomaticTutor()
        {
            lock (_tutorLock)
            {
                _automaticTutor = null;
                _lastAutomaticFrameSignature = null;
                if (_tutorRequest?.AutomaticSession != null)
                {
                    CancelTutorRequest();
                }
            }
        }

        private async Task ExplainCaptureAsync(RectangleF captureArea, AiTutorModel choice, TutorRequest request,
            WindowsOcrLine[] accepted = null)
        {
            var token = request.Cancellation.Token;
            try
            {
                var lines = accepted;
                IReadOnlyList<Languages> selectedLanguages;
                var timer = Stopwatch.StartNew();
                if (accepted == null)
                {
                    lock (_obj)
                    {
                        token.ThrowIfCancellationRequested();
                        var windowsOcr = _windowsOcr;
                        if (windowsOcr == null)
                        {
                            return;
                        }
                        selectedLanguages = windowsOcr.Recognizer.AvailableLanguages;
                        lines = windowsOcr.Recognizer.Recognize(CaptureOnce(captureArea), token);
                    }
                }
                else
                {
                    selectedLanguages = [request.AutomaticBlock.Language];
                }
                lock (_tutorLock)
                {
                    if (!IsCurrentTutorRequest(request))
                    {
                        return;
                    }
                    if (accepted == null)
                    {
                        ShowWindowsOcrText(lines);
                    }
                    if (lines.Length > 0 && request.AutomaticBlock?.Failures is null or 0)
                    {
                        _chatTextMediator.SendText(
                            AiTutorPrompt.CreateSourceMarkdown(lines.Select(line => line.Text)),
                            TextTypes.TutorMarkdown);
                    }
                }

                var ocrMs = timer.ElapsedMilliseconds;
                if (lines.Length == 0)
                {
                    PublishTutorMessage(request, "AI Tutor found no text in the selected area.", TextTypes.Info);
                    return;
                }

                if (lines.Sum(line => (long)line.Text.Length) > 16000)
                {
                    throw new AiTutorException("The capture is too large for AI Tutor. Select a smaller region.");
                }

                AiTutorProfile profile;
                try
                {
                    profile = AiTutorProfile.Load(choice);
                }
                catch (AiTutorException ex)
                {
                    throw new AiTutorException(ex.Message, blocksProvider: true);
                }
                var capture = AiTutorPrompt.CreateCaptureMessage(lines.Select(line => (line.Language, line.Text)),
                    selectedLanguages);
                var cacheText = request.AutomaticBlock is { } block ? $"auto:{block.Language}:{block.Key}" : capture;
                var key = (profile.Choice, profile.Endpoint, profile.Model, AiTutorPrompt.Version, cacheText);
                var captureChars = (int)lines.Sum(line => (long)line.Text.Length);
                var automatic = request.AutomaticBlock != null;
                lock (_tutorLock)
                {
                    if (!IsCurrentTutorRequest(request))
                    {
                        return;
                    }
                    if (_tutorCache.TryGetValue(key, out var cached))
                    {
                        _logger.LogDebug("AI Tutor cache hit: choice={Choice} model={Model} chars={Chars} auto={Auto}",
                            profile.Choice, profile.Model, captureChars, automatic);
                        _chatTextMediator.SendTutorReply(cached.Markdown, cached.GetCachedFooter());
                        CompleteTutorRequest(request);
                        request.AutomaticSession?.Completed(Environment.TickCount64, timer.ElapsedMilliseconds);
                        return;
                    }
                }

                var budget = AiTutorTokenBudget.ForCaptureChars(captureChars);
                _logger.LogDebug("AI Tutor request start: choice={Choice} model={Model} chars={Chars} budget={Budget} auto={Auto}",
                    profile.Choice, profile.Model, captureChars, budget, automatic);
                timer.Restart();
                var answer = await _tutorClient.StreamAsync(profile, capture, budget,
                    delta => PublishTutorDelta(request, delta, timer.ElapsedMilliseconds), token).ConfigureAwait(false);
                _logger.LogInformation("AI Tutor capture and OCR took {OcrMs} ms. API first text took {FirstTextMs} ms and completed in {ApiMs} ms.",
                    ocrMs, request.FirstTextMs, timer.ElapsedMilliseconds);
                lock (_tutorLock)
                {
                    if (IsCurrentTutorRequest(request))
                    {
                        _tutorCache[key] = answer;
                        ShowTutorReply(request, answer.Markdown, answer.CostFooter);
                        CompleteTutorRequest(request);
                        request.AutomaticSession?.Completed(Environment.TickCount64, timer.ElapsedMilliseconds);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // A newer capture or a settings change superseded this request.
                _logger.LogDebug("AI Tutor request canceled");
            }
            catch (AiTutorException ex)
            {
                _logger.LogWarning("AI Tutor request failed: {Reason}", ex.Message);
                FailTutorRequest(request, ex);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("AI Tutor capture failed: {ExceptionType}", ex.GetType().Name);
                FailTutorRequest(request, new AiTutorException("AI Tutor could not process the capture. Try again."));
            }
            finally
            {
                lock (_tutorLock)
                {
                    if (ReferenceEquals(_tutorRequest, request))
                    {
                        _tutorRequest = null;
                    }
                    request.Cancellation.Dispose();
                }
            }
        }

        private bool IsCurrentTutorRequest(TutorRequest request)
        {
            return ReferenceEquals(_tutorRequest, request);
        }

        private void PublishTutorDelta(TutorRequest request, string delta, long elapsedMs)
        {
            lock (_tutorLock)
            {
                if (!IsCurrentTutorRequest(request))
                {
                    return;
                }

                request.Markdown.Append(delta);
                if (!string.IsNullOrWhiteSpace(delta))
                {
                    request.FirstTextMs ??= elapsedMs;
                }
                if (request.FirstTextMs.HasValue && elapsedMs >= request.NextRenderMs)
                {
                    ShowTutorReply(request, request.Markdown.ToString());
                    request.NextRenderMs = elapsedMs + TutorRenderIntervalMs;
                }
            }
        }

        // Called with _tutorLock held so updates and cancellation reach the dispatcher in order.
        private void ShowTutorReply(TutorRequest request, string markdown, string footer = null)
        {
            _chatTextMediator.UpdateTutorReply(new TutorReplyUpdate(request.Id, markdown, !request.ReplyStarted, footer));
            request.ReplyStarted = true;
        }

        private void PublishTutorMessage(TutorRequest request, string message, TextTypes type)
        {
            lock (_tutorLock)
            {
                if (IsCurrentTutorRequest(request))
                {
                    _chatTextMediator.SendText(message, type);
                }
            }
        }

        private void CompleteTutorRequest(TutorRequest request)
        {
            if (request.AutomaticBlock != null)
            {
                request.AutomaticBlock.Settled = true;
            }
            _tutorRequest = null;
        }

        private void FailTutorRequest(TutorRequest request, AiTutorException error)
        {
            lock (_tutorLock)
            {
                if (!IsCurrentTutorRequest(request))
                {
                    return;
                }

                if (request.ReplyStarted)
                {
                    ShowTutorReply(request, request.Markdown.ToString(), $"生成中断 · {error.Message}");
                }
                else
                {
                    _chatTextMediator.SendText(error.Message, TextTypes.Error);
                }
                request.AutomaticSession?.Failed(request.AutomaticBlock, Environment.TickCount64,
                    error.Retryable, error.BlocksProvider, error.RetryAfter);
                _tutorRequest = null;
            }
        }

        private void CancelTutorRequest()
        {
            lock (_tutorLock)
            {
                var request = _tutorRequest;
                if (request == null)
                {
                    return;
                }

                _tutorRequest = null;
                request.Cancellation.Cancel();
                if (request.ReplyStarted)
                {
                    ShowTutorReply(request, request.Markdown.ToString(), "生成已取消");
                }
            }
        }

        private sealed class TutorRequest
        {
            public AutomaticTutorSession AutomaticSession { get; init; }
            public AutomaticTutorSession.Block AutomaticBlock { get; init; }
            public Guid Id { get; } = Guid.NewGuid();
            public CancellationTokenSource Cancellation { get; } = new();
            public StringBuilder Markdown { get; } = new();
            public bool ReplyStarted { get; set; }
            public long? FirstTextMs { get; set; }
            public long NextRenderMs { get; set; }
        }

        private async Task TranslateTextAsync(string text, Guid iterationId)
        {
            var translation = await _translator.TranslateTextAsync(text).ConfigureAwait(false);
            PublishTranslation(text, translation, iterationId);
        }

        private string ShowWindowsOcrText(WindowsOcrLine[] lines)
        {
            var text = string.Join(Environment.NewLine, lines.Select(line => line.Text));
            _chatTextMediator.SendOcrText(text);
            return text;
        }

        private WindowsOcrTranslationCache.FrameKey GetWindowsFrameKey(WindowsOcrLine[] lines, string original)
        {
            return new WindowsOcrTranslationCache.FrameKey(original, string.Join(",", lines.Select(line => line.Language)),
                _textProcessingConfiguration.KeepFormatting);
        }

        private async Task ShowOneShotWindowsTranslationAsync(WindowsOcrSession session, WindowsOcrLine[] lines,
            WindowsOcrTranslationCache.FrameKey key)
        {
            var request = session.TranslationCache.GetOrStart(key,
                () => TranslateWindowsTextAsync(session, lines, key.KeepFormatting));
            var translation = request == null ? null : await request.ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(translation))
            {
                _chatTextMediator.SendText("No translation available. Try again shortly.", false);
                return;
            }
            ShowTranslation(key.Text, translation);
        }

        private static async Task<string> TranslateWindowsTextAsync(WindowsOcrSession session, WindowsOcrLine[] lines,
            bool keepFormatting)
        {
            var translated = new List<string>();
            var separator = keepFormatting ? Environment.NewLine : " ";
            var start = 0;
            while (start < lines.Length)
            {
                var end = start + 1;
                var language = lines[start].Language;
                while (end < lines.Length && lines[end].Language == language)
                {
                    end++;
                }

                var source = string.Join(separator, lines[start..end].Select(line => line.Text));
                var translation = await session.Translators[language].TranslateTextAsync(source).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(translation))
                {
                    return null;
                }
                translated.Add(translation);
                start = end;
            }

            return string.Join(Environment.NewLine, translated);
        }

        private void PublishTranslation(string text, string translation, Guid iterationId)
        {
            if (!string.IsNullOrWhiteSpace(translation) && !_textResultCacheService.IsTranslatedCached(translation, iterationId))
            {
                ShowTranslation(text, translation);
            }
        }

        private void ShowTranslation(string text, string translation)
        {
            Interlocked.Exchange(ref _lastTranslatedTextTicks, DateTime.UtcNow.Ticks);
            _chatTextMediator.SendText(translation, true);
            lock (_ttsLock)
            {
                _ttsEngine.SpeechText(translation);
            }

            try
            {
                _chatTextMediator.SendText(text, translation);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to raise translated-with-original event");
            }
        }

        private int GetIterationDelayMs(IterationType lastIterationType, bool withSequentialText)
        {
            if (withSequentialText)
            {
                return 620;
            }

            switch (lastIterationType)
            {
                case IterationType.Full:
                    return 320;
                case IterationType.Short:
                    return 115;
                default:
                    return 0;
            }
        }

        private TextDetectionResult GetBestDetectionResult(Task<TextDetectionResult>[] results, int minCountSameResults)
        {
            var maxScoreIndex = 0;
            for (var i = 0; i < results.Length; i++)
            {
                maxScoreIndex = results[maxScoreIndex].Result.CompareTo(results[i].Result) > 0 ? maxScoreIndex : i;
                if (i > results.Length - minCountSameResults || results[i].Result.ValidityScore == 0)
                {
                    continue;
                }

                var intRowCount = 1;
                var inRowIndex = i;
                for (var j = i + 1; j < results.Length; j++)
                {
                    if (results[i].Result.ValidatedText == results[j].Result.ValidatedText)
                    {
                        intRowCount++;
                        inRowIndex = results[inRowIndex].Result.SourceEngine.Confidence > results[j].Result.SourceEngine.Confidence
                            ? inRowIndex
                            : j;
                    }
                }
                //If array contains multiple (=minCountSameResults) same results, consider it as the best
                if (intRowCount >= minCountSameResults)
                {
                    results[inRowIndex].Result.ValidityScore = float.MaxValue;
                    return results[inRowIndex].Result;
                }
            }

            return results[maxScoreIndex].Result;
        }

        private void TranslationConfigurationOnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TranslationConfiguration.UseAiTutorForContinuousCapture))
            {
                if (IsStarted)
                {
                    StopProcessing();
                }
                return;
            }
            if (e.PropertyName == nameof(TranslationConfiguration.AutomaticTutorTargetLanguages))
            {
                ResetAutomaticTutor();
                return;
            }
            if (e.PropertyName == nameof(TranslationConfiguration.UseAiTutorForOneShot))
            {
                CancelTutorRequest();
                return;
            }
            if (e.PropertyName == nameof(TranslationConfiguration.TutorModel))
            {
                CancelTutorRequest();
                ResetAutomaticTutor();
                return;
            }
            if (e.PropertyName == nameof(TranslationConfiguration.OcrSourceLanguages))
            {
                CancelTutorRequest();
            }
            ConfigureOcr();
            if (e.PropertyName == nameof(TranslationConfiguration.OcrSourceLanguages))
            {
                ResetAutomaticTutor();
            }
        }

        private void TtsConfigurationOnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(_ttsConfiguration.TtsLanguage)
                || e.PropertyName == nameof(_ttsConfiguration.TtsSystem))
            {
                var newTtsEngine = _ttsFactory.CreateTtsEngine(_ttsConfiguration);
                lock (_ttsLock)
                {
                    _ttsEngine.Dispose();
                    _ttsEngine = newTtsEngine;
                }
            }
        }

        private void OcrGeneralConfigurationOnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            CancelTutorRequest();
            ConfigureOcr();
            ResetAutomaticTutor();
        }

        private void ConfigureOcr()
        {
            lock (_obj)
            {
                if (_ocrGeneralConfiguration.GetConfiguration<WindowsOCRConfiguration>()?.Enabled == true)
                {
                    var recognizer = _enginesFactory.CreateWindowsRecognizer(_translationConfiguration.GetOcrSourceLanguages());
                    var translators = recognizer.AvailableLanguages.ToDictionary(language => language,
                        language => _translatorFactory.CreateTranslator(_translationConfiguration, language));
                    _windowsOcr = new WindowsOcrSession(recognizer, translators, new WindowsOcrTranslationCache(_logger));
                    _engines = [];
                }
                else
                {
                    _engines = _enginesFactory
                        .GetEngines(_ocrGeneralConfiguration.OcrConfigurations, _translationConfiguration.TranslateFromLang)
                        .ToArray();
                    _translator = _translatorFactory.CreateTranslator(_translationConfiguration);
                    _textProvider.Language = _translationConfiguration.TranslateFromLang;
                    _windowsOcr = null;
                }
                _textResultCacheService.Reset();
            }
        }

        private bool CanProcess()
        {
            var windowsOcr = _windowsOcr;
            if (windowsOcr != null)
            {
                var missing = windowsOcr.Recognizer.MissingLanguages;
                if (missing.Count > 0)
                {
                    _chatTextMediator.SendText($"Missing Windows OCR language packs: {string.Join(", ", missing)}", TextTypes.Info);
                }
                return windowsOcr.Recognizer.AvailableLanguages.Count > 0;
            }

            if (_engines.Length > 0)
            {
                return true;
            }
            _chatTextMediator.SendText("No OCR engine is selected!", false);
            return false;
        }

        public void Dispose()
        {
            CancelTutorRequest();
            lock (_ttsLock)
            {
                _ttsEngine.Dispose();
            }

            _textProvider.Dispose();
            _capturer?.Dispose();
            _onceTimeCapturer?.Dispose();
        }

        private enum IterationType : byte
        {
            None = 0,
            Full = 1,
            Short = 2
        }

        private sealed record WindowsOcrSession(WindowsOcrRecognizer Recognizer,
            IReadOnlyDictionary<Languages, ITranslator> Translators, WindowsOcrTranslationCache TranslationCache);
    }
}
