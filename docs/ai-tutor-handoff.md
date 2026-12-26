# Manual Windows AI tutor handoff

This milestone connects **Ctrl+Alt+Space** to a Chinese-first tutor when **AI Tutor** is selected for one-shot capture in **Settings → Languages**. Reuse Windows OCR and the translucent chat window. The separate OCR preview continues to show the captured text.

The manual tutor streams replies from MiniMax M Plan and direct DeepSeek. 原文 appears right after OCR, then one Markdown reply grows in place. Direct DeepSeek shows a small RMB estimate after completion. Earlier desktop and live verification is recorded below, along with steps to check the streamed reply, cancellation, and cache replay in Release.

## Code path

1. The **Use AI Tutor for one-shot captures** checkbox persists in [TranslationConfiguration](../src/Translumo.Translation/Configuration/TranslationConfiguration.cs). An unset checkbox uses ordinary translation. Windows OCR must be enabled for the checkbox to appear.
2. [ProcessOnce][one-shot] routes manual tutor captures to [ExplainCaptureAsync][explain-capture]. It updates the OCR preview, skips empty captures, and appends the recognized text to chat immediately as a `## 原文` Markdown entry. The first answer text opens one Markdown section. [AiTutorPrompt](../src/Translumo.Translation/AiTutor/AiTutorPrompt.cs) includes the OCR language context and ordered lines, and asks for a Chinese-first explanation. Automatic tutoring uses the same client and renderer.
3. The [client][tutor-client] sends an OpenAI-compatible streaming request with a local bearer key, a reusable HTTP connection, and a 30-second timeout. [AiTutorStreamReader](../src/Translumo.Translation/AiTutor/AiTutorStreamReader.cs) reads SSE, forwards answer text, and collects usage. The processing service caches only nonempty replies that reach a normal stop and `[DONE]`. A newer one-shot capture or model change cancels the active request. Interrupted partial replies stay visible with a status footer and can be retried with another capture.
4. The chat mediator sends updates to the WPF dispatcher with a reply ID. The [native renderer][renderer] refreshes one Markdown section in place at most once every 80 ms while chunks arrive, then displays the full reply at completion. Remote links and image labels are inert text. If the chat is cleared while a stream is active, updates to the removed section are discarded. The chat window does not activate itself when another window takes focus (the old `Activate()` on deactivation is gone). `Topmost` is bound to `ChatWindowConfiguration.Topmost` and can be toggled under Appearance (default on). The window's position and size (`WindowLeft`, `WindowTop`, `WindowWidth`, `WindowHeight`) are saved to settings and restored on launch only when they are still visible on a display.
5. The Settings hotkey defaults to **Ctrl+Alt+G** in [HotKeysConfiguration](../src/Translumo/HotKeys/HotKeysConfiguration.cs). Alt+G collided with Chrome and other apps, so a saved `Alt+G` binding is migrated to Ctrl+Alt+G once, guarded by `SettingsHotKeyMigrated`. The chat help text and the Hotkeys tab read the configured binding.

## Configuration and verification

Set these environment variables in the PowerShell session used to launch Release. They are local runtime settings.

| Variable | Value |
| --- | --- |
| `TRANSLUMO_TUTOR_BASE_URL` | The OpenAI-compatible base URL for the MiniMax subscription, including its API prefix. The client appends `chat/completions`. |
| `TRANSLUMO_TUTOR_MODEL` | The model ID that the account is authorized to use. |
| `TRANSLUMO_TUTOR_KEY_FILE` | Absolute path to a local UTF-8 file containing only the API key. Keep the file outside the Git checkout. |

Check the account's current endpoint and model in the [MiniMax text-generation docs](https://platform.minimax.io/docs/guides/text-generation). Build and launch using the [Windows build guide](build-and-run-windows.md). Relaunch after changing environment variables. Open Settings with **Ctrl+Alt+G**.

### Mainland China M Plan keys

The global and mainland MiniMax hosts use separate keys. A mainland M Plan key returns HTTP 401 `invalid api key` on `https://api.minimax.io/v1`. Mainland accounts use the OpenAI-compatible base URL `https://api.minimax.cn/v1`; the older `https://api.minimaxi.com/v1` host accepts the same keys, so the client posts to `https://api.minimax.cn/v1/chat/completions`. See the [mainland model invocation docs](https://platform.minimax.cn/docs/guides/text-generation).

The recommended tutor model is the third-party `DeepSeek-Flash` route (DeepSeek V4.1 Flash, checkpoint 1214). Use the exact model ID `DeepSeek-Flash`; `deepseek-flash-1214` is rejected with HTTP 400 `unknown model`. For latency the client sends `thinking: {"type": "disabled"}`, which is the fastest mode; `reasoning_effort: "none"` behaves the same. With thinking disabled the reply arrives directly in `content` as Markdown. Measured on the same three captures at 1500 output tokens, disabling thinking took about 1.7–3.0 s against 2.9–4.7 s with `reasoning_effort: "low"` (the provider default is `high`), and the replies kept the same sections and exercise answer. `MiniMax-M4` and `MiniMax-M3.1-Flash` do not support disabling thinking.

The chat panel already shows the OCR preview, so the prompt does not ask the model to repeat 原文; replies start at 中文翻译. The Chat Completions API has no context-window parameter; context is fixed by the model and the request only carries the fixed system prompt plus one OCR capture (about 330 input tokens for a short phrase). The per-request size cap is `max_completion_tokens`, sized per capture from the OCR character count by `AiTutorTokenBudget`: `clamp(600 + 1.0 × characters, 800, 6000)`. With thinking disabled and prompt version 3, distinct Japanese captures used about `232 + 0.37 × characters` output tokens on average (24 chars → 161, 46 → 216, 54 → 213–288, 255 → 327–510, 506 → 434, 915 → 558–571, 1422 → 519–762), so the formula keeps at least about 1.65× headroom over the largest reply seen for a given size and about 3× for short phrases. Short phrases use the 800 floor, and large captures stop at 6000 tokens; a capture large enough to need more can also reach the 30-second timeout. Latin text packs more characters per token, so the same budget is conservative for it.

### Direct DeepSeek

With **Use AI Tutor for one-shot captures** enabled, use the **Tutor model** dropdown in **Settings → Languages**. **MiniMax M Plan (China)** is the default and uses the existing MiniMax environment variables. **DeepSeek Flash (direct API)** calls the official DeepSeek endpoint with the `deepseek-flash` model. It uses the same prompt, Markdown renderer, and per-capture budget, passing that budget as `max_tokens`. Switching models cancels the active tutor request. The cache key includes the model choice and the resolved endpoint and model. [DeepSeek chat completions reference](https://api-docs.deepseek.com/api/create-chat-completion/)

Create an API key in the [DeepSeek console](https://platform.deepseek.com/api_keys) and save it as the only line in a local UTF-8 file outside the Git checkout. Set `TRANSLUMO_DEEPSEEK_KEY_FILE` to that file's absolute path before launching Translumo. Direct DeepSeek is billed by usage. HTTP 401 indicates an authentication problem and HTTP 402 indicates insufficient API balance. [DeepSeek pricing](https://api-docs.deepseek.com/quick_start/pricing/) · [DeepSeek error codes](https://api-docs.deepseek.com/quick_start/error_codes/)

For live testing, select **DeepSeek Flash (direct API)** and capture a synthetic example. Check that 原文 appears first, the Chinese Markdown grows in one section, and the RMB cost appears at the end. Switch to MiniMax and capture the same text to check that each provider has a separate cache. Repeat a successful capture without switching to check cache reuse.

Release builds with the new selector. Mock checks passed for settings migration and persistence, switching between providers, separate bearer keys, each provider's token-limit field, and the DeepSeek HTTP 402 message. The production client called direct `deepseek-flash` successfully with a synthetic French sentence and received Chinese translation and grammar sections in 2.34 seconds. This timing covers the client request and response. The maintainer verified the direct DeepSeek RMB footer in the Release desktop app.

#### RMB cost per reply

Completed direct DeepSeek replies show a small estimated RMB cost below the Markdown. The client requests `stream_options.include_usage` and reads token counts from the final events. The calculator applies mainland rates to cached input, uncached input, and output separately.

| RMB per million tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: |
| Off-peak | ¥0.02 | ¥1 | ¥4 |
| Peak | ¥0.04 | ¥2 | ¥8 |

The estimate uses the request's start time in Beijing. Peak is Monday to Friday, 09:00–12:00 and 14:00–18:00, excluding Chinese national statutory holidays. The built-in statutory dates cover 2026–2027. During potential peak hours in a year without a calendar, show the off-peak to peak range. Missing token counts display an unavailable estimate. [DeepSeek mainland pricing](https://api-docs.deepseek.com/zh-cn/quick_start/pricing/) · [Token usage fields](https://api-docs.deepseek.com/zh-cn/api/create-chat-completion/#response) · [2026 statutory dates](https://www.jinan.gov.cn/col/col118356/art/2026/art_5c0f206d9dc945faa30f68f8e811be7e.html) · [2027 holiday calendar](https://www.shanghai.gov.cn/nw17239/20261114/ae2a0b85227b4109ab777dfc3b8c6638.html)

An app-cache replay shows ¥0 for the current capture because it sends no API request. MiniMax replies have no cost footer. The estimate reflects published rates. The account statement reflects the settled charge.

Release built successfully. Checks covered Beijing time boundaries, statutory holidays, missing usage, MiniMax exclusion, and the smaller WPF footer. A live synthetic request returned usage and produced an off-peak estimate of ¥0.00087456. The maintainer confirmed the cost line appears on a direct DeepSeek reply in Release.

### Windows OCR language filtering

Windows OCR recognizers are not language detectors: the Japanese, French, and Spanish recognizers all transcribe English text. After recognition, the app keeps only lines that are plausible for the recognizer that produced them. Japanese requires kana or Han characters, Chinese requires Han, Korean requires Hangul, and Russian requires Cyrillic, so a Latin-only line from those recognizers is dropped. English, French, and Spanish share a script and are separated only when a line carries clues for another language and none for its own; lines without distinguishing clues, such as isolated names or digits, still pass. Japanese and Chinese lines also have the spaces that Windows OCR inserts between glyphs removed. When Japanese is the only selected/installed Windows OCR recognizer, any line containing Latin letters (including full-width forms) is dropped as Japanese-engine noise: this removes the mixed Latin/kanji garbage and Latin-only lines that the Japanese recognizer produces in that mode, while pure Japanese lines remain. With more than one recognizer selected, a Japanese line containing Latin letters is not dropped by this rule.

## Automatic tutor mode

In **Settings → Languages**, enable **Use AI Tutor for continuous capture**, choose its target languages separately from the Windows OCR languages, and select a tutor model. The mode defaults off. The initial targets are Japanese, French, and Spanish. A target also needs to be enabled and installed in Windows OCR. Use **Alt+S** to select a region and the continuous hotkey (**~** by default) to start and stop.

[WindowsTutorTextFilter](../src/Translumo.OCR/WindowsOCR/WindowsTutorTextFilter.cs) evaluates blocks locally using script and vocabulary clues. It drops common UI labels, URL-only lines, numbers and times, and ambiguous isolated text. Nearby lines can form a block, including plausible continuations and exercise choices. Ambiguous short French or Spanish text and shared Han text may need a one-shot capture. The preview shows all merged OCR lines. **原文** in chat shows the accepted block passed to the tutor.

[AutomaticTutorSession](../src/Translumo.Processing/TextProcessing/AutomaticTutorSession.cs) waits for two observations, normalizes character width and spacing, and tolerates up to two edits in longer blocks with the same numbers. An unchanged block stays settled while visible. A returning block can replay the completed in-memory result. Requests start at least one second apart. The loop cancels a replaced stream once different text is stable. Temporary failures use bounded retries and honor the provider's retry delay. Authentication or account errors pause automatic calls until capture restarts or tutor settings change.

Filtering runs after Windows OCR merges its recognition passes. The target set is the intersection of the enabled automatic targets and the selected, installed OCR languages. Each accepted block carries its inferred language and original text. Comparison uses normalized text and language, so changes to discarded lines never trigger a request. The auto cache uses the normalized block, its language, the provider, endpoint, model, and prompt version. Only completed answers are cached. In an A → B → A sequence, A can replay with a ¥0 DeepSeek footer while its answer remains cached.

For a desktop smoke test, put a French sentence, an English sentence, and a clock or menu label in the same region. Select French as the only automatic target. Check that chat shows only French under **原文** and that a paused scene produces one reply. Show a second stable sentence, then return to the first and check for cache replay. For direct DeepSeek, a completed response includes an RMB estimate and a cache replay shows ¥0.

A synthetic Windows OCR fixture found four lines and accepted only the French sentence. Local checks covered ambiguous text, a nearby exercise option, two-frame stability, replacement, paused deduplication, cache identity, and retry limits. The accepted synthetic line streamed successfully over direct DeepSeek with an RMB footer. First text took 1.98 seconds and the full response took 2.70 seconds. The maintainer also verified automatic mode with direct DeepSeek in the Release desktop app. On 2026-12-26 the automatic data path was verified live with MiniMax: synthetic Windows OCR cards (a French sentence with a clock and a menu label) were recognized by the installed French, English, and Japanese recognizers, `WindowsTutorTextFilter` accepted only the French block, and the accepted capture streamed over MiniMax `DeepSeek-Flash` in 7–8 chunks (first answer text 0.68–0.97 s, finished in 1.97–2.34 s) with the 中文翻译, 语法与用法, and 关键词 sections and no cost footer. The Release desktop automatic loop itself was not re-run for MiniMax.

### Automatic filtering and pacing tuning (2026-12-26)

- **Weighted language identification** in `WindowsTutorTextFilter`: Latin lines are scored by clue matches unique to each language (shared words such as `bien` or `venir` cancel out); the highest score wins only when it strictly beats the runner-up, and a tie is rejected as `conflict`. A line with one unique clue and no competing clue still passes. Kanji-only lines produced by the Japanese recognizer are accepted as Japanese when Japanese is a target; Han lines without Chinese clues from other recognizers stay ambiguous. `WindowsOcrLanguageFilter.LatinLanguageClues` gained teaching-subtitle vocabulary for English, French, and Spanish (the same list also feeds `WindowsOcrLineMerger.Score`).
- **Wider noise rules and block breaks** in `WindowsTutorTextFilter`: multi-word player/menu labels (`Watch later`, `Subscribe`, `Sous-titres`, `Suscribirse`, CJK menu labels), standalone timecodes, short all-caps labels (`HD`, `A1`), lesson/chapter labels, and URLs are dropped. A dropped noise line now closes the current block so text above and below it cannot be joined.
- **Session tolerance and pacing** in `AutomaticTutorSession`: 12–19 character blocks tolerate one OCR edit (two edits for ≥20 characters; shorter text still needs an exact match, and digit sequences must match). After a reply completes, the next automatic start waits half the previous reply duration, clamped to 500–3000 ms (never less than the 1 s start spacing). `WindowsTutorTextFilter.SelectBlocks` has an overload with a rejection callback for diagnostics.
- **Debug trace logging**: when the OCR frame changes, the service logs line count, accepted blocks (language/characters/lines), and rejection counts by reason (`noise`, `no-clue`, `conflict`, `not-target`). The session and `ExplainCaptureAsync` log request start, cache hit, supersede, cancellation, completion cooldown, and failure/retry/provider-blocked events via `LogDebug` (Debug `Logs/trace.txt` only; Release stays Warning and above). OCR text is not written to logs.
- **Offline verification**: the 12-case OCR language harness still passes after clue expansion. A temporary filter/session harness passed 40 checks: English line containing a French clue wins over French; `Hello, bonjour !` is rejected as conflict; no-clue title is rejected; kanji-only Japanese recognizer line accepted for Japanese target; kanji-only Chinese-recognizer line ambiguous with both targets; Chinese clues accepted; kana line rejected as not-target; nine noise forms rejected while `Good morning!` survives; a noise line between two French lines splits them into two blocks while adjacent French lines still join; exercise choice continues a Japanese block; 14-character one-edit tolerance true, `Bonjour` vs `Bonsoir` false, long 2-edit true, digit mismatch false; session needs two observations; completion cooldown blocks at +900 ms and allows at +1050 ms for a 2000 ms reply; retry backoff 1 s then settles after 3 failures; replacement after two frames. Release and Debug built with 0 errors.

### Chrome real-video checks (2026-12-26)

Three Kendra's Language School videos were played in the user's Chrome (tab group placed on the right half of the display) with the Debug build, MiniMax M Plan → `DeepSeek-Flash`, Exclude from capture on, capture region over the video text only (physical 1300,360–2500,940), and OCR source + automatic target both set to the single test language. Videos contain burned-in target text and an English gloss; YouTube CC was not used. About three minutes per language; trace is `Logs/trace20261226.txt` (copy kept locally outside the repo).

| Language / video | Changed frames (with accepted block) | Requests | API completed | Cache hits | Cancel + superseded | Failures | First text ms | Completion ms | Block chars |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| French — `mVF6WwkA670` Slow & Clear French Phrases | 84 (71) | 25 | 22 | 1 | 2 + 1 | 0 | 362–1210 (avg 722) | 1207–2396 (avg 1792) | 4–50 |
| Japanese — `LehKoS7-56M` Slow & Easy Japanese Conversation | 35 (34) | 34 | 30 | 2 | 2 + 2 | 0 | 281–936 (avg 621) | 937–2648 (avg 1817) | 3–29 |
| Spanish — `pA69U4L9KOY` Slow & Clear Spanish Phrases | 30 (12) | 10 | 10 | 0 | 0 + 0 | 0 | 388–1054 (avg 708) | 1583–2610 (avg 2099) | 12–28 |

What the trace showed:
- **Recall gap for clue-less sentences**: Spanish accepted only 12 of 30 changed frames; most rejected frames were all `no-clue` (for example `lines=3 accepted=[] rejected=[no-clue:3]`). French frames carried `no-clue` rejects in 80 of 84 frames, mostly the English gloss, but also real French lines such as `Il commence à pleuvoir.` where OCR produced `II commence a pleuvoir.` (I/l confusion and lost accent), leaving no clue word. Japanese accepted 34 of 35 because any kana passes.
- **Too-small blocks and bursts**: tiny blocks were sent (French 4 chars; Japanese 3/6/7 chars as separate requests); Japanese screens with two lines produced two blocks and 34 requests in about 3.2 minutes. In French a review/list frame at 15:34:07 recognized 25 lines and accepted six blocks at once (`French:31c/2l, 25c/1l, 49c/2l, 47c/2l, 7c/1l, 11c/1l`), queuing several requests.
- **Mechanics worked**: three cache hits (French 1, Japanese 2), three superseded blocks, four cancellations, zero failures or warnings; cooldown log matched half the reply duration (for example a 2000 ms reply produced a 1000 ms cooldown). All completed streams returned normal sections.
- **Latency**: across 62 completed streams, first text was 0.28–1.21 s and completion 0.94–2.65 s. Automatic trace lines report `AI Tutor capture and OCR took 0 ms` because per-frame OCR happens in the continuous loop before the request task; per-frame OCR time is not currently logged.

Follow-ups suggested by the data (not implemented yet):
- Improve Latin recall without accepting arbitrary UI text: tolerate small OCR edits in clue words or add a broader function-word list, and decide whether an OCR-recognizer-language line with no competing clues may pass as the target language (accepting it would also pass the English gloss when only one Latin recognizer is enabled).
- Suppress tiny blocks (for example fewer than 6 letters/characters) and limit multi-block list frames to one block per observation cycle (newest or longest), or merge adjacent blocks in the same subtitle band, to cut the Japanese request rate and the French list-frame burst.
- Add per-frame OCR duration to the automatic frame trace so OCR cost can be judged before considering frame-change skipping.

## Capture region preview

Use **Alt+S** to select the continuous capture region and **Alt+Y** to toggle its preview. The preview keeps the selection clear, draws a fine outline, and dims the rest of that display by about 30%. It stays on top while clicks and scrolling go to the underlying window. The active window keeps keyboard focus.

[CaptureRegionPreviewWindow](../src/Translumo/MVVM/Views/CaptureRegionPreviewWindow.cs) is a modeless layered window with native click-through and no-activation flags, and Windows capture exclusion. It places the mask on the display containing the largest part of the saved region and leaves the opening aligned using screen coordinates. The preview hides during region selection. It returns over the new region after **Alt+S**, or over the saved region after a one-shot capture dialog.

The Release desktop fixture verified the dimmed and clear pixels, click-through on the dimmed area and outline, focus retention, capture exclusion, and repositioning. The maintainer confirmed the **Alt+Y** behavior in Release.

## Offline desktop smoke test

Start a small OpenAI-compatible streaming stub in a separate PowerShell window. It prints the message count for each request and pauses between chunks. Use synthetic text for captures.

```powershell
$stub = Join-Path $env:TEMP ('translumo-tutor-stub-' + [guid]::NewGuid().ToString('N'))
dotnet new web --output $stub --framework net8.0 --no-https
@'
using System.Text.Json;

var app = WebApplication.Create(args);
app.MapPost("/v1/chat/completions", async (HttpContext context, JsonElement request) =>
{
    Console.WriteLine($"Tutor request with {request.GetProperty("messages").GetArrayLength()} messages");
    context.Response.ContentType = "text/event-stream";
    var token = context.RequestAborted;
    await SendAsync(JsonSerializer.Serialize(new { choices = new[] { new {
        delta = new { content = "## 语法与用法\n\n" }
    } } }));
    await Task.Delay(1500, token);
    await SendAsync(JsonSerializer.Serialize(new { choices = new[] { new {
        delta = new { content = "- **助词** 标记句中成分。\n- 例：`は` 提示话题。" }
    } } }));
    await SendAsync("""{"choices":[{"delta":{},"finish_reason":"stop"}]}""");
    await SendAsync("[DONE]");

    async Task SendAsync(string data)
    {
        await context.Response.WriteAsync($"data: {data}\n\n", token);
        await context.Response.Body.FlushAsync(token);
    }
});
app.Run("http://127.0.0.1:18765");
'@ | Set-Content -LiteralPath (Join-Path $stub 'Program.cs') -Encoding utf8
dotnet run --project $stub --no-launch-profile
```

From the repository root in a second PowerShell window, exit any running Translumo instance from the tray and launch Release with dummy credentials.

```powershell
$env:TRANSLUMO_TUTOR_BASE_URL = 'http://127.0.0.1:18765/v1'
$env:TRANSLUMO_TUTOR_MODEL = 'local-test'
$env:TRANSLUMO_TUTOR_KEY_FILE = Join-Path $env:TEMP ('tutor-dummy-' + [guid]::NewGuid().ToString('N'))
Set-Content -LiteralPath $env:TRANSLUMO_TUTOR_KEY_FILE -Value 'dummy-key' -Encoding utf8
$output = (Resolve-Path '.\src\Translumo\bin\Release\net8.0-windows10.0.19041.0\win-x64').Path
Start-Process -FilePath (Join-Path $output 'Translumo.exe') -WorkingDirectory $output
```

Open Settings with **Ctrl+Alt+G**, enable Windows OCR and the tutor checkbox, and select **MiniMax M Plan (China)** so the app uses the stub endpoint. Select a visible sentence with **Ctrl+Alt+Space**. Open chat with **Alt+T** if hidden. Check that OCR appears first, the heading appears while the stub is paused, and the list grows into the same reply. Repeat the capture and check that the stub receives no new request. Then capture two distinct sentences in quick succession. The first reply should be labeled canceled if its heading arrived, and the second should finish in a separate section. To simulate a stream failure, end the stub response after the first chunk. Check for an interruption footer and retry the same capture to confirm the partial reply was never cached. Stop the stub with **Ctrl+C** when done.

## Live provider verification

Replace all three dummy settings with the account's values and relaunch before the live test. Use a shareable Japanese sentence, a French or Spanish phrase, a bilingual capture, and a short exercise. Check Chinese translation and grammar explanations, helpful English comparisons, and the exercise answer. Compare the 原文 entry with the OCR preview. Repeat a successful capture and trigger two captures in quick succession to check reply separation. Debug `Logs/trace.txt` records capture/OCR, time to first answer text, and total API time. Release logs Warning and above. Verify that continuous capture and one-shot capture with the tutor checkbox cleared still use ordinary translation.

The streaming Release built and ran, and the maintainer confirmed it looked correct in desktop testing. A live direct DeepSeek request using a synthetic French sentence received 148 text chunks and a valid RMB estimate. First answer text arrived in 1.83 s and the stream finished in 2.62 s. The earlier test connection could not reach the mainland MiniMax endpoint. On 2026-12-26 mainland MiniMax streaming passed live through the production `AiTutorClient.StreamAsync` against `https://api.minimax.cn/v1` with `DeepSeek-Flash` (model check: `/v1/models` returned HTTP 200 in 0.30 s):
- Mixed Japanese/French capture (40 characters): 10 chunks, first answer text 1.02 s, finished in 2.65 s, 324 answer characters.
- Japanese exercise (43 characters): 9 chunks, first answer text 0.58 s, finished in 2.23 s, 303 answer characters, including 答案与解析.
- French phrase (24 characters): 7 chunks, first answer text 0.56 s, finished in 1.75 s, 290 answer characters.

All three returned 中文翻译, 语法与用法, and 关键词 with no cost footer, and the chunk timestamps spread over 1.1–1.5 s, confirming incremental delivery rather than a buffered reply. Earlier non-streaming mainland MiniMax requests had also passed.

Offline fixtures against the Release client passed for both providers. They exercised streaming request fields, text arriving before completion, separate reasoning fields, cancellation, truncated and empty streams, malformed and error events, usage on the terminal choice and in a usage-only event, missing usage, and provider-specific cost and cache footers.

## Implementation log (2026-12-24)

- `1e8f3b0` Settings hotkey and OCR tuning. Changed the default Settings hotkey from Alt+G to Ctrl+Alt+G, migrated the saved binding, updated README, README-RU, and the build guide. Added `WindowsOcrLanguageFilter` because Windows OCR recognizers are not language detectors: `ja-JP`, `fr-FR`, and `es-ES` all transcribe English text. Japanese requires kana or Han, Chinese Han, Korean Hangul, Russian Cyrillic; Latin languages are separated only when a line has clues for another language and none for its own; lines without clues and lines without letters pass. `WindowsOcrRecognizer` also strips spaces for `UseSpaceRemover` languages (Japanese and Chinese). A temporary console harness against the built `Translumo.OCR` library passed 12 cases on synthetic Windows OCR images. Mainland M Plan was verified directly: `api.minimax.cn/v1` and `api.minimaxi.com/v1` return 200, `api.minimax.io/v1` returns 401 `invalid api key`; `deepseek-flash-1214` is rejected with 400, while `DeepSeek-Flash` works.
- `4ff274d` Concise prompt, selected languages, and thinking disabled. The system prompt asks for concise sections and says `selectedLanguages` lists the OCR languages in use. The capture JSON now starts with `selectedLanguages` taken from `Recognizer.AvailableLanguages`. The client sends `thinking: {"type": "disabled"}`; measured on three captures at 1500 output tokens: 1.7–3.0 s against 2.9–4.7 s with `reasoning_effort: "low"`, with the same sections and exercise answer.
- `ed1b9cd` Removed 原文 from the prompt (version 3) and added `AiTutorTokenBudget`. Measured with DeepSeek-Flash, thinking disabled, on distinct Japanese captures: 24 chars → 161 tokens, 46 → 216, 54 → 213–288, 255 → 327–510, 506 → 434, 915 → 558–571, 1422 → 519–762. The formula is `clamp(600 + 1.0 × characters, 800, 6000)`; all sizes ended with `stop` under the computed budgets, while the same 1422-character capture ended with `length` at the earlier fixed 1500 cap.
- `9ac4c93` Immediate 原文 entry. `AiTutorPrompt.CreateSourceMarkdown` builds `## 原文` plus OCR lines escaped for Markdown (punctuation and leading list markers) joined by two-space hard breaks. `ExplainOnceAsync` sends it as `TutorMarkdown` right after recognition, before the cache check; the cached or live reply is appended after it. The `AI Tutor is preparing an explanation…` placeholder line was removed. Markdown output was checked with a temporary console harness; the desktop flow still needs a visual pass.
- `070d254` Added direct DeepSeek Flash and the small RMB cost footer using mainland pricing and Beijing request time. The maintainer verified the cost line in Release.
- `ec6b6ca` Added streaming for both providers. The chat updates one reply in place and marks partial replies on cancellation or failure. DeepSeek cost uses the streamed token counts at completion. The maintainer tested the streaming Release, and the client checks are recorded under [Live provider verification](#live-provider-verification).
- Automatic tutor mode added separate target language settings, local block selection, repeated-text suppression, and bounded retries. See [Automatic tutor mode](#automatic-tutor-mode) for the Windows OCR and direct DeepSeek checks.
- **Alt+Y** now toggles a click-through capture preview with outside dimming. See [Capture region preview](#capture-region-preview) for details and desktop verification.
- 2026-12-26 Automatic filtering and pacing tuning. `WindowsTutorTextFilter`: weighted Latin clue scoring (strict winner, tie = conflict), kanji-only Japanese when the Japanese recognizer produced the line, expanded noise rules (multi-word UI labels, timecodes, all-caps short labels, lesson labels) that break the current block, and a rejection callback overload. `WindowsOcrLanguageFilter`: expanded EN/FR/ES teaching-subtitle clues. `AutomaticTutorSession`: 12–19 char one-edit tolerance, completion-based cooldown (half reply duration clamped 500–3000 ms), failure/retry logging. `TranslationProcessingService`: frame/block/request/cache/cancel/cooldown `LogDebug` trace (Debug only) and `Completed` callbacks. Offline verification: 12/12 OCR harness plus 40/40 filter/session checks in a temporary harness; both configurations built with 0 errors. Chrome video tests and the Debug desktop trace run remain.
- 2026-12-26 MiniMax live verification (no code change). A Release rebuild at `78c8a6e` and direct probes confirmed the mainland endpoint was reachable. Production `AiTutorClient.StreamAsync` streamed the mixed Japanese/French, Japanese exercise, and French phrase captures with first text at 0.56–1.02 s and completion at 1.75–2.65 s. For automatic mode, synthetic Windows OCR cards produced by the installed recognizers went through `WindowsTutorTextFilter`: only the French sentence block was accepted (clock `12:45` and menu label `Fichier` were dropped), and the accepted capture streamed over MiniMax `DeepSeek-Flash` in 7–8 chunks with no cost footer. During that check the Release model selector was left on **MiniMax M Plan (China)**; the later desktop smoke switched it to **DeepSeek Flash (direct API)**.

- 2026-12-26 Chat window focus, topmost, and geometry. `ChatWindowConfiguration` gained `Topmost` (default true) and nullable-by-NaN `WindowLeft`/`WindowTop`/`WindowWidth`/`WindowHeight`; `ChatWindowView` restores a saved size of at least 200×100 DIPs and a saved position only when at least 80×40 DIPs of the window intersects `SystemParameters.VirtualScreen*`, then saves `Left`/`Top`/`Width`/`Height` on `SizeChanged`/`LocationChanged` after `Loaded` (the settings store debounces the write). Appearance now has a **Keep window on top** toggle with en-US/zh-CN/ru-RU strings. Verification: moving the chat window to 900×430 at (300,220) and restarting the Release app restored exactly those bounds (saved DIPs 200, 146.67, 600, 286.67). Five quick captures in Release with **MiniMax M Plan (China) → DeepSeek-Flash**, OCR languages English/French/Japanese, Exclude from capture off temporarily: five distinct cards (three French, two Japanese) were captured with selection drags completed at 1.88, 3.70, 7.89, 9.63, and 11.33 s (one overlay retry gap of 4.2 s, the other gaps 1.70–1.82 s). Each 原文 was followed only by its own reply: captures 1, 3, and 4 stopped partway with footer `生成已取消`; capture 2 and capture 5 completed fully. No text was mixed between captures. The foreground window was the source card window before and after the run (never Translumo). A separate Debug-build run with five spaced captures recorded trace timings from the app itself: OCR 208/98/129/76/135 ms, API first text 994/766/813/513/719 ms, completion 2293/1961/2454/1685/1851 ms, with no warnings logged. After the test the saved settings were restored to `ExcludeFromCaptue=true`, `Topmost=true`, `TutorModel=MiniMaxMPlan`, and chat geometry 900×430 at (300,220); Release was relaunched with both provider keys.
- 2026-12-26 Desktop targeted smoke (direct DeepSeek, Release at `78c8a6e`). OCR languages English/French/Japanese, one-shot tutor on, **Tutor model → DeepSeek Flash (direct API)**. Two cards were captured about 1.79 s apart (selection drags completed at 1.93 s and 3.73 s): a 126-character Japanese paragraph and `Vous parlez très bien français.`. The chat showed 原文 A and its 中文翻译, then the 语法与用法 reply stopped mid-line with footer `生成已取消`; a separate 原文 B followed with the complete reply (中文翻译, 语法与用法, 关键词) and footer `DeepSeek 费用约 ¥0.00101856（空闲）`. Capturing the same French card again appended another 原文 B with the identical reply and footer `DeepSeek 费用 ¥0.0000（本地缓存）`, confirming cache replay with no new charge. The chat window was enlarged to read the transcript and restored to 825×375. `Exclude from capture` was switched off to screenshot the chat window and restored to on afterward, and the model selector was returned to **MiniMax M Plan (China)**.
- 2026-12-26 Japanese-only OCR Latin filter and xUnit tests. `WindowsOcrLanguageFilter.AcceptRecognizedLine` now also drops a recognized line when Japanese is the only active Windows OCR recognizer and the line contains any Latin letter (ASCII or full-width; `IsJapaneseOnlyLatinNoise`). `WindowsOcrRecognizer` computes `japaneseOnly` from the active recognizer set and uses this check; multiple recognizers keep the previous behavior. Added `tests/Translumo.Learning.Tests` (xUnit 2.9.2, `InternalsVisibleTo` from `Translumo.OCR` and `Translumo.Processing`; `AutomaticTutorSession.Similar` is internal for direct tests). The 65 tests cover weighted identification and tie/no-clue rejection, kanji-only Japanese/Chinese ambiguity, noise labels, noise block breaks versus joins, exercise choice continuation, `Similar` length/digit rules, two-observation stability, cooldown (half duration, 500 ms floor, 3000 ms ceiling, log), retry backoff/settle, provider blocking, replacement, and `AcceptRecognizedLine`/`IsJapaneseOnlyLatinNoise` cases. Verified: `dotnet test ... -c Release` passed 65/65; existing 12-case OCR harness and 40-check filter/session harness still pass; a real Windows OCR check with a mixed `これは Apple のテストです。` image returned 0 lines for Japanese-only and 1 line when Japanese+English were both selected; Release and Debug solution builds have 0 errors.
- **Decisions (2026-12-26 from the maintainer):** in-panel buttons and status (manual capture, auto toggle, mode, stop, clear, status, model, timing) are deferred — the hotkeys are sufficient for now. Separate `translate` / `answer` modes are not planned; the single concise explain prompt stays and exercises still receive 答案与解析. The optional `ExplainCoordinator` refactor is on hold until there is a performance reason.
- **Done (2026-12-26):** chat window focus, topmost toggle, and geometry persistence are implemented and verified; the five-capture check covers response separation, focus behavior, and first-text timing (see Implementation log above).
- **Done (2026-12-26, first tuning pass):** weighted language identification, expanded EN/FR/ES clue vocabulary, wider noise rules with block breaks, 1-edit tolerance for medium blocks, adaptive completion cooldown, and automatic-mode trace logging are implemented; offline harness checks passed (see Automatic filtering and pacing tuning).
- **Done (2026-12-26):** 3-minute Chrome teaching-video checks for French, Japanese, and Spanish were run on the Debug build and trace statistics were recorded (see Chrome real-video checks). Mechanics (cache, supersede, cancel, cooldown, latency) worked; the data exposed follow-ups: clue-less sentence recall (especially Spanish and OCR-damaged French), tiny blocks, multi-block list frames, and missing per-frame OCR timing.
- Next automatic-tuning candidates (not implemented): improve Latin recall (clue-word edit tolerance or broader function words; consider OCR recognizer language when no competing clues), suppress tiny blocks and limit multi-block frames to one request per cycle or merge nearby blocks, and add per-frame OCR timing to the trace. Frame-change OCR skipping (P2) stays deferred until that OCR timing exists. A persistent xUnit test project now covers weighted language identification, noise filtering, block joining/breaking, session pacing (stability, cooldown floor/ceiling, retries, provider blocking, replacement), and the Japanese-only Latin filter: `tests/Translumo.Learning.Tests` (run `dotnet test tests/Translumo.Learning.Tests/Translumo.Learning.Tests.csproj -c Release`; 65 tests pass). SSE parsing, prompt assembly, and coordinator tests remain future coverage.
- Remaining optional desktop check: repeat the automatic loop in the Release desktop app with MiniMax (the 2026-12-26 MiniMax automatic check used the production OCR/filter/stream pipeline rather than the desktop loop).
- Provider settings with DPAPI storage (stage 5) and Google translation latency remain open.
- The prompt currently has no 原文 section, so the reply is not a standalone document without the chat's 原文 entry.

[one-shot]: ../src/Translumo.Processing/TranslationProcessingService.cs#L116
[explain-capture]: ../src/Translumo.Processing/TranslationProcessingService.cs
[tutor-client]: ../src/Translumo.Translation/AiTutor/AiTutorClient.cs#L13
[renderer]: ../src/Translumo/MVVM/Views/MarkdownChatRenderer.cs#L12

