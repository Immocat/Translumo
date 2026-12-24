# Windows screen OCR and language learning

This fork extends Translumo into a Windows learning tool for Japanese, French, and Spanish. A learner selects a screen rectangle and triggers one capture with a hotkey or button. The app reads the rectangle locally and shows the original text, a translation, grammar notes, and vocabulary in a translucent panel. Exercise mode can provide an answer and explain it. Automatic mode follows changes in the selected region after it finds stable target-language text worth explaining.

This plan covers the Windows desktop app. Synchronization, browser extensions, and other platforms are outside its scope. The initial source walkthrough started at upstream commit `a5d90e8`. The current development milestone is the [manual AI tutor](ai-tutor-handoff.md).

## Implementation history

| Commit | Delivered | Verification |
| --- | --- | --- |
| `be610ac` | Enabled French and Spanish as Windows OCR sources, changed the defaults to Alt+S and Ctrl+Alt+Space, and added the translucent OCR preview. Documented Debug and Release build steps and recovery from the asset extraction loop. | Debug and Release built. The maintainer verified basic OCR. Windows exposed English, Simplified Chinese, French, Japanese, and Spanish after the Spanish capability was installed. |
| `ba4a286` | Added Windows OCR language checkboxes. The Windows path decodes each capture once, runs one pass per selected installed language, and merges overlapping readings by screen position. Normal translation uses the chosen source language for each group of adjacent lines. | The maintainer verified the settings and mixed capture in Release. A synthetic capture benchmark measured about 43, 68, and 119 ms median for one, two, and five passes respectively, including the merge. |
| `2632203` | Cached successful Windows OCR translations so a recurring frame can be shown again. Shared in-flight requests and allowed retry after an empty or failed result. Continuous capture publishes results for the current frame. | Mock-based checks passed for A → B → A, in-flight reuse, and retry. Release built and the maintainer reported that repeat behavior mostly worked. |

Google translation remains available. A diagnostic probe returned HTTP 429 on the primary endpoint and HTTP 200 on the fallback during testing. Google latency changes were deferred.

## How the existing application handles a capture

```text
Hotkey or UI → region capture → OCR and validity scoring → translator → chat or overlay
```

1. [Hotkey events][hotkeys] include a one-shot action and a continuous toggle. [ChatWindowViewModel][chat-view-model] handles those events, and [ChatWindowModel][chat-model] forwards them to [ProcessOnce and StartProcessing][processing]. The [tray control][tray] opens the app's settings and chat.
2. [ScreenCapturerFactory][capture] can fall back between BitBlt and DX11. The [one-shot worker][once] prefers BitBlt, captures the supplied rectangle, waits for enabled OCR engines, and asks the translator to handle the best result. The underlying translation task can continue after the worker's ten-second wait expires.
3. [OcrEnginesFactory][ocr-factory] constructs enabled OCR engines. [WindowsOCREngine][windows-ocr] uses the configured locale to create a Windows recognizer. [TextDetectionProvider][detect] passes detected lines to the validity predictor. [LanguageDescriptorFactory][languages] already defines French and Spanish locales and marks both as translation-only. The language enum already contains both entries. Verify OCR availability and predictor behavior for those locales when enabling them.
4. The [continuous loop][loop] checks OCR validity and text caching, chooses a result, and queues up to four translation tasks. [TextResultCacheService][cache] manages rolling OCR and translated-output deduplication. The future explanation cache also needs the source language, output mode, provider/model, and prompt settings so changes in those inputs produce the correct result.
5. [TranslatorFactory][translators] builds the provider behind [ITranslator][translator-interface], which returns a completed string without a cancellation token. The [result path][result] publishes translation and original-plus-translation events and invokes TTS. The [UI mediator][mediator] exposes those events to the desktop app. Use that path for the initial one-shot result. Streaming will need an explicit request lifetime and incremental UI events.
6. [ChatWindowView][chat-view] already has a translucent, borderless WPF window with a `RichTextBox`. Its [code-behind][chat-code] handles topmost behavior. [App.xaml.cs][di] registers services and [ConfigurationStorage][config] handles settings loading and saving.

## Explanation contract

Use the selected OCR source language as context for the model. Preserve the source text, and default to Chinese for the translation, grammar notes, vocabulary definitions, and exercise reasoning. Add short English glosses or comparisons when they explain a distinction more clearly.

The default `explain` mode should return Markdown sections for 原文, 翻译, 语法 / 讲解, and 关键词. Include readings or pronunciation and part of speech where useful. Use `translate` for the original and translation and `answer` for exercise answers and reasoning. Include 答案与解析 when an exercise calls for it. The Markdown panel needs headings, emphasis, lists, code, and quotes. Formula rendering and a web view are outside the planned UI scope.

Start with locally recognized text. A future vision mode could help with vertical text, tables, and complex layouts. Treat OCR content as data in prompts. If automatic mode later includes preceding text for context, limit it to one or two accepted sentences.

## Stage 0 · Toolchain and baseline

The [desktop project][wpf] is C# and WPF on `net8.0-windows10.0.19041.0`, targeting `win-x64`. Install the x64 .NET 8 SDK using an approved Windows setup method. The SDK provides the CLI and build tools for this solution. Verify it with `dotnet --list-sdks` and `dotnet --info`. Add the Japanese Windows OCR capability if the Japanese recognizer is unavailable. Start with Windows OCR, which needs no separately installed Python environment. [Microsoft's Windows SDK installation instructions](https://learn.microsoft.com/dotnet/core/install/windows).

From the repository root, build the solution with `dotnet build Translumo.sln -c Debug`. The current [prebuild target][prebuild] uses `$(SolutionDir)`. It runs [binaries_extract.bat][assets] to download and copy a large release archive containing Python, EasyOCR models, and prediction assets. Keep the prediction assets for Windows OCR scoring. If the download fails, check the release URL in the script and confirm the expected archive layout before retrying. A later build-path fix can resolve the script relative to the project so project-only build and publish commands work.

Launch the resulting app, select Japanese Windows OCR and Chinese translation, and use a region with ordinary Japanese text. Verify both the one-shot and continuous hotkeys and inspect the logs for capture, OCR, or translator failures. Record the result and tag the verified baseline as `baseline-upstream`.

## Stage 1 · One-shot LLM explanation

Add a manual AI Tutor mode to the existing one-shot capture. Route the full merged capture to one OpenAI-compatible client and show the completed Markdown reply using the existing WPF chat window. Start with MiniMax M Plan. Zhipu GLM and DeepSeek profiles remain follow-up work. Keep normal translation available. The [AI tutor handoff](ai-tutor-handoff.md) describes configuration, the prompt, and the next agent's verification steps.

Use non-streaming `chat/completions` for the first milestone and add incremental UI updates in stage 3. Verify Japanese, French, Spanish, mixed text, and exercises, plus offline, authentication, and timeout failures. Track OCR and API elapsed time separately. Live MiniMax access is pending.

## Stage 2 · French and Spanish OCR

The Windows OCR portion shipped ahead of stage 1. French and Spanish use `fr-FR` and `es-ES`. Broader live tutor sample verification follows once the provider is configured. EasyOCR support for additional languages is deferred.

## Stage 3 · Streaming explanation panel

Adapt the existing chat window. Keep it movable, resizable, translucent, and configurable for topmost behavior. Avoid stealing focus from the source app and save window geometry. Provide manual capture, auto toggle, mode selection, stop, and clear, with capture/request status, model, and timing.

Parse Markdown with Markdig and display it using WPF `FlowDocument`. Read SSE through a cancellable `ILlmClient.StreamAsync` and pass start, update, finish, and error events to the UI. An `ExplainCoordinator` should own the active request and completed-result cache. Use request identity to reject late updates after replacement or cancellation. Marshal updates to the WPF dispatcher. A manual stop should cancel network work and stop updates. Check five quick captures for response mix-ups, focus behavior, and time to first text. The original plan targets roughly one to three seconds to first streamed text under normal conditions.

## Stage 4 · Automatic mode and relevance filtering

Reuse the existing continuous capture path. A selected rectangle can contain menus, subtitles, multiple languages, or unrelated content. Filter OCR output for useful text in the selected target language before sending a model request. Examples include ordinary subtitles, sentences, phrases, vocabulary, and exercises. Skip the request when no text qualifies. Decide how to identify languages, segment mixed content, and handle ambiguous results during this stage.

Apply normalization and change detection to the filtered text. Start with a similarity threshold of 0.9 using normalized edit distance, and require the new text to be stable across two observations before requesting an explanation. Tune the interval against actual subtitle behavior. Handle empty text before computing similarity. Reuse completed results on cache hits. When a newer stable result arrives, cancel the previous request and reject its late updates. Back off for rate limits and timeouts, starting at one, two, and four seconds, capped at fifteen seconds.

Check that subtitle changes update the panel and paused video produces no repeated requests. With a mixed capture, only the accepted target-language text should be submitted. An unrelated-only capture should make no request. Track first streamed text and total latency, with initial targets under three and eight seconds respectively under normal network conditions.

## Stage 5 · Settings and distribution

Expose provider selection, endpoint and model, API key, mode, token limit, timeout, prompt template, and a connection test. Store keys locally with Windows DPAPI and keep credential material out of logs, samples, and Git. Publish a self-contained Windows x64 build after resolving the project-level prebuild path. Test a fresh configuration, provider switching, and startup of the packaged app. Rename the app and replace icons at this stage. Preserve [the upstream license](../LICENSE) and copyright notices.

## Verification and handoff updates

Keep a small set of shareable screenshots covering the three languages, sentences, exercises, captions, vertical text, low contrast, and cluttered regions. Record OCR accuracy and latency after OCR or prompt changes. Keep private samples local. Add focused xUnit coverage when introducing SSE parsing, prompt assembly, and coordination for cancellation and debounce. Run automatic mode for one to two hours and track memory, request frequency, rate-limit responses, and UI responsiveness.

Record the completed stage, build and smoke-test results, and open decisions in the next handoff update. Work in small commits on the development branch and keep upstream synchronization separate. The original planning estimate is roughly two to three weeks including buffer, with two to three working days for the baseline and initial one-shot LLM flow.

[hotkeys]: ../src/Translumo/HotKeys/HotKeysServiceManager.cs#L13
[chat-view-model]: ../src/Translumo/MVVM/ViewModels/ChatWindowViewModel.cs#L83
[chat-model]: ../src/Translumo/MVVM/Models/ChatWindowModel.cs#L55
[processing]: ../src/Translumo.Processing/TranslationProcessingService.cs#L84
[tray]: ../src/Translumo/UserControls/TrayControl.xaml.cs#L10
[capture]: ../src/Translumo/Services/ScreenCapturerFactory.cs#L19
[once]: ../src/Translumo.Processing/TranslationProcessingService.cs#L308
[ocr-factory]: ../src/Translumo.OCR/OcrEnginesFactory.cs#L29
[windows-ocr]: ../src/Translumo.OCR/WindowsOCR/WindowsOCREngine.cs#L29
[detect]: ../src/Translumo.Processing/TextProcessing/TextDetectionProvider.cs#L40
[languages]: ../src/Translumo.Infrastructure/Language/LanguageDescriptorFactory.cs#L40
[loop]: ../src/Translumo.Processing/TranslationProcessingService.cs#L122
[cache]: ../src/Translumo.Processing/TextProcessing/TextResultCacheService.cs#L42
[translators]: ../src/Translumo.Translation/TranslatorFactory.cs#L11
[translator-interface]: ../src/Translumo.Translation/ITranslator.cs#L5
[result]: ../src/Translumo.Processing/TranslationProcessingService.cs#L360
[mediator]: ../src/Translumo/Services/ChatUITextMediator.cs#L8
[chat-view]: ../src/Translumo/MVVM/Views/ChatWindowView.xaml#L17
[chat-code]: ../src/Translumo/MVVM/Views/ChatWindowView.xaml.cs#L75
[di]: ../src/Translumo/App.xaml.cs#L157
[config]: ../src/Translumo/Configuration/ConfigurationStorage.cs#L46
[wpf]: ../src/Translumo/Translumo.csproj#L9
[prebuild]: ../src/Translumo/Translumo.csproj#L151
[assets]: ../binaries_extract.bat#L4
[ocr-helper]: ../src/Translumo.OCR/WindowsOCR/WindowsOCRHelper.cs#L28
