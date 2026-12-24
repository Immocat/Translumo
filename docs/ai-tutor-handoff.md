# Manual Windows AI tutor handoff

This milestone connects **Ctrl+Alt+Space** to a Chinese-first tutor when **AI Tutor** is selected for one-shot capture in **Settings → Languages**. Reuse Windows OCR and the translucent chat window. The separate OCR preview continues to show the captured text.

The manual tutor is implemented. Release built successfully. A loopback harness exercised the production one-shot service with Windows OCR and synthetic English and Japanese text. It verified the ordered capture payload, dummy bearer authentication, cache reuse, missing credentials, HTTP 401 and 429, empty-response retry, the 30-second timeout, superseded-request cancellation, and ordinary Translate mode. The WPF renderer was checked for headings, emphasis, list numbering, code, and inert image labels. Live MiniMax access and an interactive desktop pass are the remaining checks.

## Code path

1. The **Use AI Tutor for one-shot captures** checkbox persists in [TranslationConfiguration](../src/Translumo.Translation/Configuration/TranslationConfiguration.cs). An unset checkbox uses ordinary translation. Windows OCR must be enabled for the checkbox to appear.
2. [ProcessOnce][one-shot] routes tutor captures to [ExplainOnceAsync][explain-once]. It updates the OCR preview, skips empty captures, and appends the recognized text to the chat panel immediately as a `## 原文` Markdown entry. When the reply arrives it is appended right after that entry, starting at `## 中文翻译`; there is no placeholder line in between, and cached replies are appended the same way. [AiTutorPrompt](../src/Translumo.Translation/AiTutor/AiTutorPrompt.cs) creates one versioned prompt that includes the selected OCR languages and ordered source-language hints, and asks for concise Markdown sections. Continuous capture uses the ordinary translation path.
3. The [client][tutor-client] sends a non-streaming OpenAI-compatible request with a 30-second timeout, a reusable HTTP connection, and a local bearer key. It reads the final answer content. Successful answers are cached in memory by endpoint, model, prompt version, and capture. Retry an error with another one-shot capture. A newer one-shot capture cancels the previous tutor request.
4. The desktop chat receives a `TutorMarkdown` event and uses the [native renderer][renderer]. It wraps the answer in a single WPF section so removing a chat entry also removes all its Markdown blocks. Remote links and image labels are inert text. Streaming and automatic tutor capture follow in later milestones.

## Configuration and verification

Set these environment variables in the PowerShell session used to launch Release. They are local runtime settings.

| Variable | Value |
| --- | --- |
| `TRANSLUMO_TUTOR_BASE_URL` | The OpenAI-compatible base URL for the subscription, including its API prefix. The client appends `chat/completions`. |
| `TRANSLUMO_TUTOR_MODEL` | The model ID that the account is authorized to use. |
| `TRANSLUMO_TUTOR_KEY_FILE` | Absolute path to a local UTF-8 file containing only the API key. Keep the file outside the Git checkout. |

Check the account's current endpoint and model in the [MiniMax text-generation docs](https://platform.minimax.io/docs/guides/text-generation). Build and launch using the [Windows build guide](build-and-run-windows.md). Relaunch after changing environment variables. Open Settings with **Ctrl+Alt+G**.

### Mainland China M Plan keys

The global and mainland MiniMax hosts use separate keys. A mainland M Plan key returns HTTP 401 `invalid api key` on `https://api.minimax.io/v1`. Mainland accounts use the OpenAI-compatible base URL `https://api.minimax.cn/v1`; the older `https://api.minimaxi.com/v1` host accepts the same keys, so the client posts to `https://api.minimax.cn/v1/chat/completions`. See the [mainland model invocation docs](https://platform.minimax.cn/docs/guides/text-generation).

The recommended tutor model is the third-party `DeepSeek-Flash` route (DeepSeek V4.1 Flash, checkpoint 1214). Use the exact model ID `DeepSeek-Flash`; `deepseek-flash-1214` is rejected with HTTP 400 `unknown model`. For latency the client sends `thinking: {"type": "disabled"}`, which is the fastest mode; `reasoning_effort: "none"` behaves the same. With thinking disabled the reply arrives directly in `content` as Markdown. Measured on the same three captures at 1500 output tokens, disabling thinking took about 1.7–3.0 s against 2.9–4.7 s with `reasoning_effort: "low"` (the provider default is `high`), and the replies kept the same sections and exercise answer. `MiniMax-M4` and `MiniMax-M3.1-Flash` do not support disabling thinking.

The chat panel already shows the OCR preview, so the prompt does not ask the model to repeat 原文; replies start at 中文翻译. The Chat Completions API has no context-window parameter; context is fixed by the model and the request only carries the fixed system prompt plus one OCR capture (about 330 input tokens for a short phrase). The per-request size cap is `max_completion_tokens`, sized per capture from the OCR character count by `AiTutorTokenBudget`: `clamp(600 + 1.0 × characters, 800, 6000)`. With thinking disabled and prompt version 3, distinct Japanese captures used about `232 + 0.37 × characters` output tokens on average (24 chars → 161, 46 → 216, 54 → 213–288, 255 → 327–510, 506 → 434, 915 → 558–571, 1422 → 519–762), so the formula keeps at least about 1.65× headroom over the largest reply seen for a given size and about 3× for short phrases. Short phrases use the 800 floor, and large captures stop at 6000 tokens; a capture large enough to need more can also reach the 30-second timeout. Latin text packs more characters per token, so the same budget is conservative for it.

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

Open Settings with **Ctrl+Alt+G**, enable Windows OCR and the tutor checkbox, then select a visible sentence with **Ctrl+Alt+Space**. Open chat with **Alt+T**. Confirm that the OCR preview and formatted Chinese stub reply appear, and that the stub receives one request with two messages. Repeat the capture and check that the answer is displayed again without a new stub request. To check failure handling, change the stub's return value to `Results.StatusCode(401)` or `Results.StatusCode(429)` and restart it. Use a different capture to avoid reusing the successful cached response. For the empty-response case, return an empty `content` string. Stop the stub with **Ctrl+C** when done.

## Live provider verification

Replace all three dummy settings with the account's values and relaunch before the live test. Use a shareable Japanese sentence, a French or Spanish phrase, a bilingual capture, and a short exercise. Check Chinese translation and grammar explanations, helpful English comparisons, and the exercise answer. Compare the preserved source with the OCR preview. Repeat a successful capture and trigger two captures in quick succession to verify that the newer reply wins. Debug trace logs contain separate capture/OCR and API timings. Verify that continuous capture and one-shot capture with the tutor checkbox cleared still use normal translation. Live MiniMax verification is pending.

[one-shot]: ../src/Translumo.Processing/TranslationProcessingService.cs#L114
[explain-once]: ../src/Translumo.Processing/TranslationProcessingService.cs#L438
[tutor-client]: ../src/Translumo.Translation/AiTutor/AiTutorClient.cs#L13
[renderer]: ../src/Translumo/MVVM/Views/MarkdownChatRenderer.cs#L12
