using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Translumo.Translation.AiTutor
{
    internal static class AiTutorStreamReader
    {
        internal static async Task<(string Markdown, JsonElement Usage)> ReadAsync(Stream body,
            Action<string> onDelta, CancellationToken token)
        {
            using var reader = new StreamReader(body, Encoding.UTF8, leaveOpen: true);
            var eventData = new StringBuilder();
            var answer = new StringBuilder();
            JsonElement usage = default;
            string finishReason = null;

            while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line)
            {
                token.ThrowIfCancellationRequested();
                const string dataPrefix = "data:";
                if (line.StartsWith(dataPrefix, StringComparison.Ordinal))
                {
                    if (eventData.Length > 0)
                    {
                        eventData.Append('\n');
                    }
                    var start = dataPrefix.Length;
                    if (line.Length > start && line[start] == ' ')
                    {
                        start++;
                    }
                    eventData.Append(line.AsSpan(start));
                }
                if (line.Length != 0 || eventData.Length == 0)
                {
                    continue;
                }

                var data = eventData.ToString();
                eventData.Clear();
                if (data == "[DONE]")
                {
                    return Finish(answer.ToString(), finishReason, usage);
                }

                using var chunk = JsonDocument.Parse(data);
                var root = chunk.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null))
                {
                    throw new AiTutorException("AI Tutor returned a stream error. Try a new capture.");
                }

                if (root.TryGetProperty("usage", out var counts) && counts.ValueKind == JsonValueKind.Object)
                {
                    usage = counts.Clone();
                }
                if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array ||
                    choices.GetArrayLength() == 0 || choices[0].ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var choice = choices[0];
                if (choice.TryGetProperty("finish_reason", out var reason) && reason.ValueKind == JsonValueKind.String)
                {
                    finishReason = reason.GetString();
                }

                if (choice.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object &&
                    delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String &&
                    content.GetString() is { Length: > 0 } text)
                {
                    answer.Append(text);
                    onDelta(text);
                }
            }

            throw new AiTutorException("AI Tutor's response ended before completion. Try a new capture.", retryable: true);
        }

        private static (string Markdown, JsonElement Usage) Finish(string markdown, string reason, JsonElement usage)
        {
            if (reason == "length")
            {
                throw new AiTutorException("AI Tutor reached its response limit. Try selecting a smaller region.");
            }
            if (reason != "stop")
            {
                throw new AiTutorException("AI Tutor's response ended before completion. Try a new capture.");
            }
            if (string.IsNullOrWhiteSpace(markdown))
            {
                throw new AiTutorException("AI Tutor returned no explanation. Try a new capture.");
            }
            return (markdown, usage);
        }
    }
}
