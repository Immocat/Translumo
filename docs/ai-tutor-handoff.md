# Manual Windows AI tutor handoff

This milestone connects **Ctrl+Alt+Space** to a Chinese-first tutor when **AI Tutor** is selected for one-shot capture in **Settings → Languages**. Reuse Windows OCR and the translucent chat window. The separate OCR preview continues to show the captured text.

The manual tutor is implemented. Release built successfully. A loopback harness exercised the production one-shot service with Windows OCR and synthetic English and Japanese text. It verified the ordered capture payload, dummy bearer authentication, cache reuse, missing credentials, HTTP 401 and 429, empty-response retry, the 30-second timeout, superseded-request cancellation, and ordinary Translate mode. The WPF renderer was checked for headings, emphasis, list numbering, code, and inert image labels. Live MiniMax access and an interactive desktop pass are the remaining checks.

## Code path

1. The **Use AI Tutor for one-shot captures** checkbox persists in [TranslationConfiguration](../src/Translumo.Translation/Configuration/TranslationConfiguration.cs). An unset checkbox uses ordinary translation. Windows OCR must be enabled for the checkbox to appear.
2. [ProcessOnce][one-shot] routes tutor captures to [ExplainOnceAsync][explain-once]. It updates the OCR preview, skips empty captures, and creates one versioned [prompt](../src/Translumo.Translation/AiTutor/AiTutorPrompt.cs) with ordered source-language hints. Continuous capture uses the ordinary translation path.
3. The [client][tutor-client] sends a non-streaming OpenAI-compatible request with a 30-second timeout, a reusable HTTP connection, and a local bearer key. It reads the final answer content. Successful answers are cached in memory by endpoint, model, prompt version, and capture. Retry an error with another one-shot capture. A newer one-shot capture cancels the previous tutor request.
4. The desktop chat receives a `TutorMarkdown` event and uses the [native renderer][renderer]. It wraps the answer in a single WPF section so removing a chat entry also removes all its Markdown blocks. Remote links and image labels are inert text. Streaming and automatic tutor capture follow in later milestones.

## Configuration and verification

Set these environment variables in the PowerShell session used to launch Release. They are local runtime settings.

| Variable | Value |
| --- | --- |
| `TRANSLUMO_TUTOR_BASE_URL` | The OpenAI-compatible base URL for the subscription, including its API prefix. The client appends `chat/completions`. |
| `TRANSLUMO_TUTOR_MODEL` | The model ID that the account is authorized to use. |
| `TRANSLUMO_TUTOR_KEY_FILE` | Absolute path to a local UTF-8 file containing only the API key. Keep the file outside the Git checkout. |

Check the account's current endpoint and model in the [MiniMax text-generation docs](https://platform.minimax.io/docs/guides/text-generation). The maintainer's local handoff records the chosen key-file location once available. Build and launch using the [Windows build guide](build-and-run-windows.md). Relaunch after changing environment variables.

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

Enable Windows OCR and the tutor checkbox, then select a visible sentence with **Ctrl+Alt+Space**. Open chat with **Alt+T**. Confirm that the OCR preview and formatted Chinese stub reply appear, and that the stub receives one request with two messages. Repeat the capture and check that the answer is displayed again without a new stub request. To check failure handling, change the stub's return value to `Results.StatusCode(401)` or `Results.StatusCode(429)` and restart it. Use a different capture to avoid reusing the successful cached response. For the empty-response case, return an empty `content` string. Stop the stub with **Ctrl+C** when done.

## Live provider verification

Replace all three dummy settings with the account's values and relaunch before the live test. Use a shareable Japanese sentence, a French or Spanish phrase, a bilingual capture, and a short exercise. Check Chinese translation and grammar explanations, helpful English comparisons, and the exercise answer. Compare the preserved source with the OCR preview. Repeat a successful capture and trigger two captures in quick succession to verify that the newer reply wins. Debug trace logs contain separate capture/OCR and API timings. Verify that continuous capture and one-shot capture with the tutor checkbox cleared still use normal translation. Live MiniMax verification is pending.

[one-shot]: ../src/Translumo.Processing/TranslationProcessingService.cs#L114
[explain-once]: ../src/Translumo.Processing/TranslationProcessingService.cs#L438
[tutor-client]: ../src/Translumo.Translation/AiTutor/AiTutorClient.cs#L13
[renderer]: ../src/Translumo/MVVM/Views/MarkdownChatRenderer.cs#L12
