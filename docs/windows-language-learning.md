# Windows screen OCR and language learning

This fork extends Translumo into a Windows learning tool for Japanese, French, and Spanish. A learner selects a screen rectangle and triggers one capture with a hotkey or button. The app reads the rectangle locally and shows the original text, a translation, grammar notes, and vocabulary in a translucent panel. Exercise mode can provide an answer and explain it. Automatic mode follows changes in the selected region after it finds stable target-language text worth explaining.

This plan covers the Windows desktop app. Synchronization, browser extensions, and other platforms are outside its scope. The initial source walkthrough started at upstream commit `a5d90e8`. The [AI tutor](ai-tutor-handoff.md) has provider selection, streaming, a direct DeepSeek cost estimate, and opt-in automatic capture with local filtering.

## Implementation history

| Commit | Delivered | Verification |
| --- | --- | --- |
| `be610ac` | Enabled French and Spanish as Windows OCR sources, changed the defaults to Alt+S and Ctrl+Alt+Space, and added the translucent OCR preview. Documented Debug and Release build steps and recovery from the asset extraction loop. | Debug and Release built. The maintainer verified basic OCR. Windows exposed English, Simplified Chinese, French, Japanese, and Spanish after the Spanish capability was installed. |
| `ba4a286` | Added Windows OCR language checkboxes. The Windows path decodes each capture once, runs one pass per selected installed language, and merges overlapping readings by screen position. Normal translation uses the chosen source language for each group of adjacent lines. | The maintainer verified the settings and mixed capture in Release. A synthetic capture benchmark measured about 43, 68, and 119 ms median for one, two, and five passes respectively, including the merge. |
| `2632203` | Cached successful Windows OCR translations so a recurring frame can be shown again. Shared in-flight requests and allowed retry after an empty or failed result. Continuous capture publishes results for the current frame. | Mock-based checks passed for A → B → A, in-flight reuse, and retry. Release built and the maintainer reported that repeat behavior mostly worked. |
| `7406e34` | Connected the manual AI tutor: non-streaming OpenAI-compatible client, versioned prompt, in-memory reply cache, cancellation by a newer capture, WPF Markdown renderer, and the offline verification handoff. | Loopback harness passed request format, source-language hints, cache reuse, cancellation, missing credentials, 401/429, empty reply, timeout, and Markdown rendering. Live provider and interactive desktop checks were pending. |
| `1e8f3b0` | Moved the Settings hotkey from Alt+G to Ctrl+Alt+G and migrated a saved Alt+G binding once. Dropped Windows OCR lines that are implausible for the recognizer that produced them, removed CJK glyph spacing, and set the tutor request to `reasoning_effort: "low"` with `max_completion_tokens: 1500`. Documented the mainland MiniMax endpoint. | Release built. Ctrl+Alt+G opened Settings, the Hotkeys tab showed Ctrl+Alt+G, and the chat help text used it. A recognizer harness passed 12 cases over English, Japanese, French, Spanish, and mixed images. A mainland M Plan key reached `api.minimax.cn/v1` with `DeepSeek-Flash`; the global host returned 401. |
| `4ff274d` | Made tutor replies concise, added `selectedLanguages` to the capture message, and switched the client to `thinking: {"type": "disabled"}` for DeepSeek-Flash. | Release built. On three live captures, replies took 1.7–3.0 s against 2.9–4.7 s with `low` effort and kept the sections and the exercise answer. |
| `ed1b9cd` | Removed the 原文 section from the tutor prompt, bumped the prompt version to 3, and added `AiTutorTokenBudget`, which sizes `max_completion_tokens` per capture as `clamp(600 + 1.0 × characters, 800, 6000)`. | Release built. Live DeepSeek-Flash replies for captures from 24 to 1422 characters used 161–762 tokens and ended with `stop` under the computed budgets. |
| `9ac4c93` | Appended the recognized text to the chat panel immediately as a `## 原文` Markdown entry and appended the model reply after it, with no placeholder line. OCR lines are Markdown-escaped with hard line breaks. | Release built. Generated Markdown checked for escaping and line breaks. Interactive desktop pass of the new panel flow is pending. |
| `070d254` | Added the direct DeepSeek Flash choice and the small RMB estimate based on mainland peak and off-peak rates. | The maintainer confirmed the cost line in Release. |
| `ec6b6ca` | Streamed MiniMax and DeepSeek into separate replies across captures, kept partial replies labeled on interruption, and used final DeepSeek usage for the RMB footer. | Release built and the maintainer tested it. Both offline stream fixtures passed. Direct DeepSeek passed live, and the mainland MiniMax endpoint was unreachable from the test connection. |
| `0b4c22a` | Added opt-in automatic tutoring with separate targets, local filtering, stability checks, and deduplication. | Local fixtures and the live direct DeepSeek check passed. The maintainer verified automatic mode with direct DeepSeek in Release. Live MiniMax verification is pending. |
| Capture preview | Made Alt+Y toggle a click-through preview with a clear capture region and about 30% dimming outside it. | Release desktop checks verified focus, mouse hit testing, dimming, and capture exclusion. The maintainer confirmed the behavior. |
| Follow-up (2026-12-26) | No code change; verified the MiniMax path live after earlier test connections could not reach the endpoint. | Production streaming client against `api.minimax.cn/v1` (`DeepSeek-Flash`) delivered 7–10 SSE chunks per capture, first text at 0.56–1.02 s, finished in 1.75–2.65 s. Automatic data path: synthetic Windows OCR cards accepted only the French sentence through `WindowsTutorTextFilter` and streamed over MiniMax in 7–8 chunks (1.97–2.34 s) with no cost footer. |
| Desktop smoke (2026-12-26) | No code change; ran the overlapping-capture and cache-replay smoke with direct DeepSeek in Release. | Captures 1.79 s apart: the first reply stopped mid-语法与用法 with footer 生成已取消, and the second reply completed in its own 原文 section with live cost `¥0.00101856（空闲）`. A repeat capture replayed the cached reply with `本地缓存 ¥0.0000`. |
| Chat window focus and geometry (2026-12-26) | Made Topmost configurable under Appearance (`ChatWindowConfiguration.Topmost`, default on) and saved/restored the chat window position and size when still on screen. The forced `Activate()` on deactivation had already been removed in `78c8a6e`. | Release: moving the window to 900×430 at (300,220) and restarting restored the same bounds. Five quick captures: 原文/reply pairs matched, superseded replies ended with 生成已取消, captures 2 and 5 completed, and the foreground stayed on the source card window. Debug trace: OCR 76–208 ms, first text 513–994 ms, completion 1.69–2.45 s. |
| Automatic filter and pacing tuning (2026-12-26) | Weighted Latin clue scoring (strict winner, ties rejected), kanji-only Japanese accepted from the Japanese recognizer, expanded EN/FR/ES teaching-subtitle clues, wider noise rules with block breaks, one-edit tolerance for 12–19 char blocks, completion-based cooldown (half reply duration, 500–3000 ms), and Debug-only automatic trace logging. | Offline harness: 12/12 OCR language cases and 40/40 filter/session checks passed; Release and Debug built with 0 errors. |
| Japanese-only OCR Latin filter and xUnit tests (2026-12-26) | Dropped lines containing Latin letters (ASCII/full-width) when Japanese is the only Windows OCR recognizer; added `tests/Translumo.Learning.Tests` covering weighted language identification, noise filtering, session pacing, and the new OCR filter rule. | `dotnet test` passed 65/65; existing OCR harness 12/12 and filter/session harness still pass; real OCR mixed Japanese/Latin image returned 0 lines in Japanese-only mode and 1 line with Japanese+English; Release and Debug built with 0 errors. |
| Chrome teaching-video checks (2026-12-26) | No code change; ran the Debug build against French, Japanese, and Spanish Kendra's Language School videos (burned-in target text + English gloss) for about three minutes each with MiniMax → DeepSeek-Flash. | Trace: French 25 requests/22 completed/1 cache hit, Japanese 34/30/2, Spanish 10/10/0; zero failures; first text 0.28–1.21 s, completion 0.94–2.65 s. Findings: clue-less misses (Spanish 12/30 frames accepted, OCR-damaged French), tiny blocks, multi-block list frames, no per-frame OCR timing. |

Google translation remains available. A diagnostic probe returned HTTP 429 on the primary endpoint and HTTP 200 on the fallback during testing. Google latency changes were deferred.

## How the existing application handles a capture

```text
Hotkey or UI → region capture → OCR → ordinary translation or manual AI tutor → chat
```

1. [Hotkey events][hotkeys] include a one-shot action and a continuous toggle. [ChatWindowViewModel][chat-view-model] handles those events, and [ChatWindowModel][chat-model] forwards them to [StartProcessing][start] and [ProcessOnce][processing]. The [tray control][tray] opens the app's settings and chat.
2. [ScreenCapturerFactory][capture] can fall back between BitBlt and DX11. One-shot capture prefers BitBlt and uses the supplied rectangle. The [ordinary one-shot worker][once] applies the selected translator. The tutor route uses the same capture helper and sends one merged result through its own client.
3. [OcrEnginesFactory][ocr-factory] constructs enabled OCR engines. The [Windows recognizer][windows-ocr] decodes the capture once, runs one pass per selected installed language, filters out lines that are implausible for the recognizer's language, removes spaces between Japanese or Chinese glyphs, and merges overlapping results. [LanguageDescriptorFactory][languages] defines the locales, including French and Spanish. The legacy [detection path][detect] uses a validity predictor.
4. The [continuous loop][loop] displays the merged Windows OCR text and reuses successful translations through the [Windows translation cache][windows-cache]. The legacy [text cache][cache] handles OCR validity and deduplication for the older processing path.
5. [TranslatorFactory][translators] builds the provider behind [ITranslator][translator-interface]. The [result path][result] publishes translation and original-plus-translation events and invokes TTS. The [UI mediator][mediator] exposes events to the desktop app, including the `## 原文` entry and Markdown tutor replies.
6. [ChatWindowView][chat-view] already has a translucent, borderless WPF window with a `RichTextBox`. Its [code-behind][chat-code] handles topmost behavior. [App.xaml.cs][di] registers services and [ConfigurationStorage][config] handles settings loading and saving.
7. Both tutor modes run through [TranslationProcessingService][tutor-service]. [AiTutorPrompt][prompt] builds the system message and capture JSON and formats 原文. [AiTutorTokenBudget][budget] sizes the output limit. [AiTutorClient][tutor-client] reads the provider stream with a 30-second timeout. [WindowsOcrLanguageFilter][ocr-filter] holds script and Latin clues shared with the merger and automatic tutor filter.

## Explanation contract

Use the selected OCR source language as context for the model. Preserve the source text, and default to Chinese for the translation, grammar notes, vocabulary definitions, and exercise reasoning. Add short English glosses or comparisons when they explain a distinction more clearly.

The chat panel shows the recognized text under 原文 as soon as OCR finishes, before the reply arrives; the default `explain` mode then appends concise Markdown sections for 中文翻译, 语法与用法, and 关键词, so the reply does not repeat 原文. Include readings or pronunciation and part of speech where useful. Use `translate` for the original and translation and `answer` for exercise answers and reasoning. Include 答案与解析 when an exercise calls for it. The Markdown panel needs headings, emphasis, lists, code, and quotes. Formula rendering and a web view are outside the planned UI scope.

Start with locally recognized text. A future vision mode could help with vertical text, tables, and complex layouts. Treat OCR content as data in prompts. If automatic mode later includes preceding text for context, limit it to one or two accepted sentences.

## Stage 0 · Toolchain and baseline

The [desktop project][wpf] is C# and WPF on `net8.0-windows10.0.19041.0`, targeting `win-x64`. Install the x64 .NET 8 SDK using an approved Windows setup method. The SDK provides the CLI and build tools for this solution. Verify it with `dotnet --list-sdks` and `dotnet --info`. Add the Japanese Windows OCR capability if the Japanese recognizer is unavailable. Start with Windows OCR, which needs no separately installed Python environment. [Microsoft's Windows SDK installation instructions](https://learn.microsoft.com/dotnet/core/install/windows).

From the repository root, build the solution with `dotnet build Translumo.sln -c Debug`. The current [prebuild target][prebuild] uses `$(SolutionDir)`. It runs [binaries_extract.bat][assets] to download and copy a large release archive containing Python, EasyOCR models, and prediction assets. Keep the prediction assets for Windows OCR scoring. If the download fails, check the release URL in the script and confirm the expected archive layout before retrying. A later build-path fix can resolve the script relative to the project so project-only build and publish commands work.

Launch the resulting app, select Japanese Windows OCR and Chinese translation, and use a region with ordinary Japanese text. Verify both the one-shot and continuous hotkeys and inspect the logs for capture, OCR, or translator failures. Record the result and tag the verified baseline as `baseline-upstream`.

## Stage 1 · One-shot LLM explanation

The manual tutor now has a single-choice model setting for the configured MiniMax M Plan and the direct DeepSeek Flash API. MiniMax remains the default. Direct DeepSeek replies show a small RMB estimate based on returned token counts and the applicable mainland rate. The [AI tutor handoff](ai-tutor-handoff.md#direct-deepseek) records key setup, the pricing rules, and verification steps.

Manual AI Tutor sends the full merged capture and shows Markdown in the existing WPF chat window. The mainland MiniMax profile uses `DeepSeek-Flash`, while the direct DeepSeek profile uses `deepseek-flash` and a separate key. Both disable thinking and size the token budget to the capture. The maintainer verified the direct DeepSeek RMB footer in Release. The [AI tutor handoff](ai-tutor-handoff.md) describes configuration, the prompt, measured timings, and remaining checks.

The original one-shot implementation passed loopback checks for request format, cache reuse, cancellation, missing credentials, HTTP 401 and 429, empty reply, timeout, and Markdown rendering. Live DeepSeek-Flash probes covered Japanese, French, mixed Japanese/French, and an exercise, with concise replies on captures from 24 to 1422 OCR characters.

## Stage 2 · French and Spanish OCR

The Windows OCR portion shipped ahead of stage 1. French and Spanish use `fr-FR` and `es-ES`. Live tutor probes passed for Japanese, French, and a mixed Japanese/French capture; Spanish uses the same recognizer path and remains to be checked in the desktop flow. EasyOCR support for additional languages is deferred.

## Stage 3 · Streaming explanation panel

The manual tutor streams MiniMax M Plan and direct DeepSeek responses into the existing WPF chat. 原文 appears first. The first answer text opens a Markdown section and subsequent updates refresh that section on the WPF dispatcher. The processing service uses request identity to keep successive captures separate. Canceled or interrupted partial replies remain visible with a status line, and only completed replies enter the cache.

The final DeepSeek event supplies usage for the small RMB footer. A cache replay shows ¥0. Debug traces record capture/OCR, first answer text, and total API time. The maintainer confirmed the streaming Release build looked correct in desktop testing. Live MiniMax streaming passed on 2026-12-26: three synthetic captures streamed with first text at 0.56–1.02 s and completion at 1.75–2.65 s. The [handoff](ai-tutor-handoff.md#live-provider-verification) records provider checks and the steps for testing rapid captures and cache replay.

Window behavior: the chat window does not steal focus when another window is active; `Topmost` is configurable in Appearance (default on), and the window's position and size are saved to settings and restored on launch when still visible. In Release, moving the window to 900×430 at (300,220) and restarting restored the same bounds. Five quick captures (1.70–1.82 s apart, one 4.2 s overlay-retry gap) kept every 原文/reply pair separate, labeled the superseded partial replies 生成已取消, completed the second and fifth replies, and kept the foreground on the source window. A separate Debug run recorded OCR 76–208 ms, first answer text 513–994 ms, and completion 1.69–2.45 s for five completed captures.

Deferred by the maintainer: in-panel buttons and status (capture, auto toggle, mode, stop, clear, status, model, timing) stay out of scope for now because the hotkeys are sufficient. Separate `translate` and `answer` modes are not planned; the single concise explain prompt remains and exercises still receive 答案与解析. The optional `ExplainCoordinator` refactor is on hold until there is a performance reason.

## Stage 4 · Automatic mode and relevance filtering

Automatic tutor mode reuses the continuous Windows OCR path. It has its own opt-in switch and target language choices. It accepts nearby blocks with target-language evidence, skips common UI clutter and ambiguous isolated text, and sends no request when nothing qualifies. Manual capture remains useful for ambiguous material.

The automatic loop waits for two observations, tolerates small recognition changes in longer text, and reuses completed results for repeated blocks. Starts are spaced by at least one second and the loop keeps one automatic request in flight. A newer stable replacement cancels the old stream. Rate limits and timeouts back off with up to two retries. The MiniMax path for automatic captures passed live on 2026-12-26 through Windows OCR, the local filter, and the production stream client. See the [automatic tutor handoff](ai-tutor-handoff.md#automatic-tutor-mode) for settings and testing.

Filtering and pacing tuning (2026-12-26): Latin language identification scores unique clue matches and accepts a strict winner while ties are rejected as conflicts; kanji-only lines from the Japanese recognizer are accepted when Japanese is a target; EN/FR/ES clue vocabulary was expanded for teaching subtitles. Noise rules cover multi-word player labels, timecodes, short all-caps labels, lesson labels, and URLs, and a dropped noise line breaks the block. Medium blocks (12–19 characters) tolerate one OCR edit, completed replies set a 500–3000 ms completion-based cooldown (never below the 1 s start spacing), and Debug trace logs changed frames, accepted blocks, rejection reasons, request start, cache hits, supersede, cancellation, cooldown, and retries without recording OCR text. Offline verification passed 12/12 OCR language cases and 40/40 filter/session checks. On 2026-12-26 about three minutes per language were run against Kendra's Language School videos in Chrome (French `mVF6WwkA670`, Japanese `LehKoS7-56M`, Spanish `pA69U4L9KOY`) on the Debug build with MiniMax → `DeepSeek-Flash`: French 25 requests / 22 completed / 1 cache hit, Japanese 34 requests / 30 completed / 2 cache hits, Spanish 10 requests / 10 completed; zero failures; first text 0.28–1.21 s and completion 0.94–2.65 s. The trace exposed clue-less sentence misses (Spanish 12/30 accepted frames; OCR-damaged French such as `II commence a pleuvoir`), tiny blocks, multi-block list frames, and missing per-frame OCR timing. Follow-ups are listed in the handoff. Frame-change OCR skipping stays deferred until OCR timing is traced.

Check that subtitle changes update the panel and paused video produces no repeated requests. With a mixed capture, only the accepted target-language text should be submitted. An unrelated-only capture should make no request. Track first streamed text and total latency, with initial targets under three and eight seconds respectively under normal network conditions.

## Stage 5 · Settings and distribution

Expose provider selection, endpoint and model, API key, mode, token limit, timeout, prompt template, and a connection test. Store keys locally with Windows DPAPI and keep credential material out of logs, samples, and Git. Publish a self-contained Windows x64 build after resolving the project-level prebuild path. Test a fresh configuration, provider switching, and startup of the packaged app. Rename the app and replace icons at this stage. Preserve [the upstream license](../LICENSE) and copyright notices.

## Verification and handoff updates

Keep a small set of shareable screenshots covering the three languages, sentences, exercises, captions, vertical text, low contrast, and cluttered regions. Record OCR accuracy and latency after OCR or prompt changes. Keep private samples local. `tests/Translumo.Learning.Tests` now has focused xUnit coverage for automatic filtering, noise rules, session pacing, and the Japanese-only OCR Latin filter (65 tests). SSE parsing, prompt assembly, and coordinator coverage remain future additions. Run automatic mode for one to two hours and track memory, request frequency, rate-limit responses, and UI responsiveness.

Record the completed stage, build and smoke-test results, and open decisions in the next handoff update. Work in small commits on the development branch and keep upstream synchronization separate. The original planning estimate is roughly two to three weeks including buffer, with two to three working days for the baseline and initial one-shot LLM flow.

[hotkeys]: ../src/Translumo/HotKeys/HotKeysServiceManager.cs#L13
[chat-view-model]: ../src/Translumo/MVVM/ViewModels/ChatWindowViewModel.cs#L83
[chat-model]: ../src/Translumo/MVVM/Models/ChatWindowModel.cs#L55
[start]: ../src/Translumo.Processing/TranslationProcessingService.cs#L95
[processing]: ../src/Translumo.Processing/TranslationProcessingService.cs#L114
[tray]: ../src/Translumo/UserControls/TrayControl.xaml.cs#L10
[capture]: ../src/Translumo/Services/ScreenCapturerFactory.cs#L19
[once]: ../src/Translumo.Processing/TranslationProcessingService.cs#L374
[ocr-factory]: ../src/Translumo.OCR/OcrEnginesFactory.cs#L29
[windows-ocr]: ../src/Translumo.OCR/WindowsOCR/WindowsOcrRecognizer.cs#L33
[detect]: ../src/Translumo.Processing/TextProcessing/TextDetectionProvider.cs#L40
[languages]: ../src/Translumo.Infrastructure/Language/LanguageDescriptorFactory.cs#L40
[loop]: ../src/Translumo.Processing/TranslationProcessingService.cs#L143
[windows-cache]: ../src/Translumo.Processing/TextProcessing/WindowsOcrTranslationCache.cs#L20
[cache]: ../src/Translumo.Processing/TextProcessing/TextResultCacheService.cs#L42
[translators]: ../src/Translumo.Translation/TranslatorFactory.cs#L11
[translator-interface]: ../src/Translumo.Translation/ITranslator.cs#L5
[result]: ../src/Translumo.Processing/TranslationProcessingService.cs#L626
[mediator]: ../src/Translumo/Services/ChatUITextMediator.cs#L8
[chat-view]: ../src/Translumo/MVVM/Views/ChatWindowView.xaml#L17
[chat-code]: ../src/Translumo/MVVM/Views/ChatWindowView.xaml.cs#L82
[di]: ../src/Translumo/App.xaml.cs#L157
[config]: ../src/Translumo/Configuration/ConfigurationStorage.cs#L46
[wpf]: ../src/Translumo/Translumo.csproj#L9
[prebuild]: ../src/Translumo/Translumo.csproj#L152
[assets]: ../binaries_extract.bat#L4
[ocr-helper]: ../src/Translumo.OCR/WindowsOCR/WindowsOCRHelper.cs#L28
[ocr-filter]: ../src/Translumo.OCR/WindowsOCR/WindowsOcrLanguageFilter.cs
[prompt]: ../src/Translumo.Translation/AiTutor/AiTutorPrompt.cs
[budget]: ../src/Translumo.Translation/AiTutor/AiTutorTokenBudget.cs
[tutor-client]: ../src/Translumo.Translation/AiTutor/AiTutorClient.cs
[tutor-service]: ../src/Translumo.Processing/TranslationProcessingService.cs
