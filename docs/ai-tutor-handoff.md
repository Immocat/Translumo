# Manual Windows AI tutor handoff

This milestone connects **Ctrl+Alt+Space** to a Chinese-first tutor when **AI Tutor** is selected for one-shot capture in **Settings → Languages**. Reuse Windows OCR and the translucent chat window. The separate OCR preview continues to show the captured text.

## Implementation plan

1. Add a persisted one-shot mode to the language settings. Keep the current translation mode as the default for existing installations.
2. Route recognized one-shot text from [TranslationProcessingService](../src/Translumo.Processing/TranslationProcessingService.cs) to a tutor client. Send the entire capture in one request, in reading order, with source-language hints. Skip empty captures. Keep continuous capture on the existing translation path.
3. Use a cancellable OpenAI-compatible chat completion client with a timeout and a reusable HTTP connection. Start with MiniMax. Read the final answer content, use a versioned prompt, and keep errors and diagnostics free of the key and capture text. Cache successful answers and keep failed requests eligible for retry. A newer one-shot capture supersedes an older tutor response.
4. Route the answer as Markdown through the desktop mediator. Parse with Markdig and render native WPF elements into the existing chat `FlowDocument`. Support headings, paragraphs, emphasis, lists, quotes, and code. Use inert text for links and image labels. Streaming and automatic tutor capture follow in later milestones.

## Configuration and verification

Set these environment variables in the PowerShell session used to launch Release. They are local runtime settings.

| Variable | Value |
| --- | --- |
| `TRANSLUMO_TUTOR_BASE_URL` | The OpenAI-compatible base URL for the subscription, including its API prefix. The client appends `chat/completions`. |
| `TRANSLUMO_TUTOR_MODEL` | The model ID that the account is authorized to use. |
| `TRANSLUMO_TUTOR_KEY_FILE` | Absolute path to a local UTF-8 file containing only the API key. Keep the file outside the Git checkout. |

Check the account's current endpoint and model in the [MiniMax text-generation docs](https://platform.minimax.io/docs/guides/text-generation). The maintainer's local handoff records the chosen key-file location once available. Build and launch using the [Windows build guide](build-and-run-windows.md). Relaunch after changing environment variables.

Before live access is available, use a fake HTTP response containing `choices[0].message.content` and Markdown sections. Verify the body contains one system prompt and one capture with ordered source lines, that the app uses the answer content, and that a 401, 429, timeout, or empty reply gives a readable error. Use dummy credentials for local tests.

For the live test, use a shareable Japanese sentence, a French or Spanish phrase, a bilingual capture, and a short exercise. Check Chinese translation and grammar explanations, helpful English comparisons, and the exercise answer. Compare the original with the OCR preview. Repeat a successful capture to verify cache reuse and trigger two captures in quick succession to verify that the newer reply wins. Record OCR time and API time separately. Verify that a continuous capture and a one-shot capture in Translate mode still use normal translation. Live MiniMax verification is pending because the key is unavailable for this milestone.
