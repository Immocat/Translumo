# Manual Windows AI tutor handoff

This milestone connects **Ctrl+Alt+Space** to a Chinese-first tutor when **AI Tutor** is selected for one-shot capture in **Settings → Languages**. Reuse Windows OCR and the translucent chat window. The separate OCR preview continues to show the captured text.

The manual tutor is implemented and has passed the loopback harness and live mainland MiniMax probes. The loopback harness exercised the production one-shot service with Windows OCR and synthetic text: ordered capture payload, dummy bearer authentication, cache reuse, missing credentials, HTTP 401 and 429, empty-response retry, the 30-second timeout, superseded-request cancellation, ordinary Translate mode, and WPF Markdown rendering. Live probes with a mainland M Plan key and `DeepSeek-Flash` (thinking disabled) covered Japanese, French, mixed Japanese/French, and an exercise; latency and output sizes are recorded below. Verified interactively in Release: **Ctrl+Alt+G** opens Settings, the Hotkeys tab and chat help show **Ctrl+Alt+G**, the OCR language checkboxes and the **Exclude from capture** toggle work, and a live Japanese capture rendered as Markdown in the chat window (taken at the MiniMax-M4 step, before the 原文 entry was added). Still to check interactively: the immediate 原文 entry followed by the reply, cache reuse on a repeated capture, a superseded capture, an exercise capture, Spanish OCR, and ordinary translation with the tutor checkbox cleared. The rest of this section records the offline flow and the remaining interactive checks; "Implementation log" at the end lists what each recent commit changed.

## Code path

1. The **Use AI Tutor for one-shot captures** checkbox persists in [TranslationConfiguration](../src/Translumo.Translation/Configuration/TranslationConfiguration.cs). An unset checkbox uses ordinary translation. Windows OCR must be enabled for the checkbox to appear.
2. [ProcessOnce][one-shot] routes tutor captures to [ExplainOnceAsync][explain-once]. It updates the OCR preview, skips empty captures, and appends the recognized text to the chat panel immediately as a `## 原文` Markdown entry. When the reply arrives it is appended right after that entry, starting at `## 中文翻译`; there is no placeholder line in between, and cached replies are appended the same way. [AiTutorPrompt](../src/Translumo.Translation/AiTutor/AiTutorPrompt.cs) creates one versioned prompt that includes the selected OCR languages and ordered source-language hints, and asks for concise Markdown sections. Continuous capture uses the ordinary translation path.
3. The [client][tutor-client] sends a non-streaming OpenAI-compatible request with a 30-second timeout, a reusable HTTP connection, and a local bearer key. It reads the final answer content. Successful answers are cached in memory by endpoint, model, prompt version, and capture. Retry an error with another one-shot capture. A newer one-shot capture cancels the previous tutor request.
4. The desktop chat receives a `TutorMarkdown` event and uses the [native renderer][renderer]. It wraps the answer in a single WPF section so removing a chat entry also removes all its Markdown blocks. Remote links and image labels are inert text. Streaming and automatic tutor capture follow in later milestones.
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

For live testing, select **DeepSeek Flash (direct API)** and capture a short synthetic example. Check that 原文 appears first and a Chinese Markdown reply follows. Switch back to MiniMax and capture the same text to check that the two models use separate replies. Repeat a successful capture without switching to check cache reuse.

Release builds with the new selector. Mock checks passed for settings migration and persistence, switching between providers, separate bearer keys, each provider's token-limit field, and the DeepSeek HTTP 402 message. The production client called direct `deepseek-flash` successfully with a synthetic French sentence and received Chinese translation and grammar sections in 2.34 seconds. This timing covers the client request and response. The maintainer verified the direct DeepSeek RMB footer in the Release desktop app.

#### RMB cost per reply

Direct DeepSeek replies show a small estimated RMB cost below the Markdown. DeepSeek returns token usage. Apply the mainland price for cached input, uncached input, and output separately.

| RMB per million tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: |
| Off-peak | ¥0.02 | ¥1 | ¥4 |
| Peak | ¥0.04 | ¥2 | ¥8 |

The estimate uses the request's start time in Beijing. Peak is Monday to Friday, 09:00–12:00 and 14:00–18:00, excluding Chinese national statutory holidays. The built-in statutory dates cover 2026–2027. During potential peak hours in a year without a calendar, show the off-peak to peak range. Missing token counts display an unavailable estimate. [DeepSeek mainland pricing](https://api-docs.deepseek.com/zh-cn/quick_start/pricing/) · [Token usage fields](https://api-docs.deepseek.com/zh-cn/api/create-chat-completion/#response) · [2026 statutory dates](https://www.jinan.gov.cn/col/col118356/art/2026/art_5c0f206d9dc945faa30f68f8e811be7e.html) · [2027 holiday calendar](https://www.shanghai.gov.cn/nw17239/20261114/ae2a0b85227b4109ab777dfc3b8c6638.html)

An app-cache replay shows ¥0 for the current capture because it sends no API request. MiniMax replies have no cost footer. The estimate reflects published rates. The account statement reflects the settled charge.

Release built successfully. Checks covered Beijing time boundaries, statutory holidays, missing usage, MiniMax exclusion, and the smaller WPF footer. A live synthetic request returned usage and produced an off-peak estimate of ¥0.00087456. The maintainer confirmed the cost line appears on a direct DeepSeek reply in Release.

### Windows OCR language filtering

Windows OCR recognizers are not language detectors: the Japanese, French, and Spanish recognizers all transcribe English text. After recognition, the app keeps only lines that are plausible for the recognizer that produced them. Japanese requires kana or Han characters, Chinese requires Han, Korean requires Hangul, and Russian requires Cyrillic, so a Latin-only line from those recognizers is dropped. English, French, and Spanish share a script and are separated only when a line carries clues for another language and none for its own; lines without distinguishing clues, such as isolated names or digits, still pass. Japanese and Chinese lines also have the spaces that Windows OCR inserts between glyphs removed.

## Offline desktop smoke test

Start a small OpenAI-compatible stub in a separate PowerShell window. The stub prints the message count for each request. Use synthetic text for captures.

```powershell
$stub = Join-Path $env:TEMP ('translumo-tutor-stub-' + [guid]::NewGuid().ToString('N'))
dotnet new web --output $stub --framework net8.0 --no-https
@'
var app = WebApplication.Create(args);
app.MapPost("/v1/chat/completions", (System.Text.Json.JsonElement request) =>
{
    Console.WriteLine($"Tutor request with {request.GetProperty("messages").GetArrayLength()} messages");
    return Results.Json(new { choices = new[] { new {
        message = new { content = "## 语法与用法\n\n- **助词** 标记句中成分。\n- 例：`は` 提示话题。" }
    } } });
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

Open Settings with **Ctrl+Alt+G**, enable Windows OCR and the tutor checkbox, and select **MiniMax M Plan (China)** so the app uses the configured stub endpoint. Select a visible sentence with **Ctrl+Alt+Space**. Open chat with **Alt+T**. Confirm that the OCR preview and formatted Chinese stub reply appear, and that the stub receives one request with two messages. Repeat the capture and check that the answer is displayed again without a new stub request. To check failure handling, change the stub's return value to `Results.StatusCode(401)` or `Results.StatusCode(429)` and restart it. Use a different capture to avoid reusing the successful cached response. For the empty-response case, return an empty `content` string. Stop the stub with **Ctrl+C** when done.

## Live provider verification

Replace all three dummy settings with the account's values and relaunch before the live test. Use a shareable Japanese sentence, a French or Spanish phrase, a bilingual capture, and a short exercise. Check Chinese translation and grammar explanations, helpful English comparisons, and the exercise answer. Compare the 原文 entry with the OCR preview. Repeat a successful capture and trigger two captures in quick succession to verify that the newer reply wins. Debug trace logs contain separate capture/OCR and API timings; Release logs only Warning and above, so the `AI Tutor capture and OCR took … API took …` information line appears in the Debug `Logs/trace.txt` only. Verify that continuous capture and one-shot capture with the tutor checkbox cleared still use normal translation.

Live provider status: a mainland M Plan key works on `https://api.minimax.cn/v1` with `DeepSeek-Flash`; see the mainland section above for settings and measured timings. Interactive checks still open are listed at the end of the introduction.

## Implementation log (2026-12-24)

- `1e8f3b0` Settings hotkey and OCR tuning. Changed the default Settings hotkey from Alt+G to Ctrl+Alt+G, migrated the saved binding, updated README, README-RU, and the build guide. Added `WindowsOcrLanguageFilter` because Windows OCR recognizers are not language detectors: `ja-JP`, `fr-FR`, and `es-ES` all transcribe English text. Japanese requires kana or Han, Chinese Han, Korean Hangul, Russian Cyrillic; Latin languages are separated only when a line has clues for another language and none for its own; lines without clues and lines without letters pass. `WindowsOcrRecognizer` also strips spaces for `UseSpaceRemover` languages (Japanese and Chinese). A temporary console harness against the built `Translumo.OCR` library passed 12 cases on synthetic Windows OCR images. Mainland M Plan was verified directly: `api.minimax.cn/v1` and `api.minimaxi.com/v1` return 200, `api.minimax.io/v1` returns 401 `invalid api key`; `deepseek-flash-1214` is rejected with 400, while `DeepSeek-Flash` works.
- `4ff274d` Concise prompt, selected languages, and thinking disabled. The system prompt asks for concise sections and says `selectedLanguages` lists the OCR languages in use. The capture JSON now starts with `selectedLanguages` taken from `Recognizer.AvailableLanguages`. The client sends `thinking: {"type": "disabled"}`; measured on three captures at 1500 output tokens: 1.7–3.0 s against 2.9–4.7 s with `reasoning_effort: "low"`, with the same sections and exercise answer.
- `ed1b9cd` Removed 原文 from the prompt (version 3) and added `AiTutorTokenBudget`. Measured with DeepSeek-Flash, thinking disabled, on distinct Japanese captures: 24 chars → 161 tokens, 46 → 216, 54 → 213–288, 255 → 327–510, 506 → 434, 915 → 558–571, 1422 → 519–762. The formula is `clamp(600 + 1.0 × characters, 800, 6000)`; all sizes ended with `stop` under the computed budgets, while the same 1422-character capture ended with `length` at the earlier fixed 1500 cap.
- `9ac4c93` Immediate 原文 entry. `AiTutorPrompt.CreateSourceMarkdown` builds `## 原文` plus OCR lines escaped for Markdown (punctuation and leading list markers) joined by two-space hard breaks. `ExplainOnceAsync` sends it as `TutorMarkdown` right after recognition, before the cache check; the cached or live reply is appended after it. The `AI Tutor is preparing an explanation…` placeholder line was removed. Markdown output was checked with a temporary console harness; the desktop flow still needs a visual pass.

### Open items

- Interactive desktop pass of the current build: 原文 entry then reply appended, repeat capture reuses the cache without a new request, two quick captures keep only the newer reply, Japanese/French/Spanish/mixed/exercise captures, and ordinary translation with the tutor checkbox cleared.
- Debug trace timing check (`Logs/trace.txt`) to separate capture/OCR time from API time in the app.
- Streaming replies (stage 3), automatic mode and relevance filtering (stage 4), provider/model/mode settings UI with DPAPI storage (stage 5), and Google translation latency.
- The prompt currently has no 原文 section, so the reply is not a standalone document without the chat's 原文 entry.

[one-shot]: ../src/Translumo.Processing/TranslationProcessingService.cs#L114
[explain-once]: ../src/Translumo.Processing/TranslationProcessingService.cs#L438
[tutor-client]: ../src/Translumo.Translation/AiTutor/AiTutorClient.cs#L13
[renderer]: ../src/Translumo/MVVM/Views/MarkdownChatRenderer.cs#L12

