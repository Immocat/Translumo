using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Translumo.Translation.AiTutor
{
    public sealed class AiTutorClient : IDisposable
    {
        private readonly HttpClient _http;

        public AiTutorClient() : this(new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        }))
        {
        }

        internal AiTutorClient(HttpClient http)
        {
            _http = http;
        }

        public async Task<AiTutorAnswer> ExplainAsync(AiTutorProfile profile, string captureMessage, int maxCompletionTokens,
            CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var token = timeout.Token;

            try
            {
                var key = (await File.ReadAllTextAsync(profile.KeyFile, token).ConfigureAwait(false)).Trim();
                if (key.Length == 0 || key.AsSpan().ContainsAny(" \t\r\n"))
                {
                    throw new AiTutorException("The AI Tutor key file must contain one API key.");
                }

                using var request = new HttpRequestMessage(HttpMethod.Post, profile.Endpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                var isDeepSeek = profile.Choice == AiTutorModel.DeepSeekFlash;
                request.Content = JsonContent.Create(new Dictionary<string, object>
                {
                    ["model"] = profile.Model,
                    ["messages"] = new[]
                    {
                        new { role = "system", content = AiTutorPrompt.SystemMessage },
                        new { role = "user", content = captureMessage }
                    },
                    ["stream"] = false,
                    ["thinking"] = new { type = "disabled" },
                    [isDeepSeek ? "max_tokens" : "max_completion_tokens"] = maxCompletionTokens
                });

                var requestStarted = DateTimeOffset.UtcNow;
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new AiTutorException(response.StatusCode switch
                    {
                        HttpStatusCode.Unauthorized when isDeepSeek =>
                            "DeepSeek authentication failed. Check the direct DeepSeek API key.",
                        HttpStatusCode.PaymentRequired when isDeepSeek =>
                            "DeepSeek reported insufficient API balance (HTTP 402). Check your DeepSeek account balance.",
                        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                            "AI Tutor authentication failed. Check the key, endpoint, and model access.",
                        HttpStatusCode.TooManyRequests => "AI Tutor was rate-limited. Try a new capture shortly.",
                        _ => $"AI Tutor returned HTTP {(int)response.StatusCode}."
                    });
                }

                await using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                using var json = await JsonDocument.ParseAsync(body, cancellationToken: token).ConfigureAwait(false);
                var root = json.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array &&
                    choices.GetArrayLength() > 0 && choices[0].ValueKind == JsonValueKind.Object)
                {
                    var markdown = ReadAnswer(choices[0]);
                    return new AiTutorAnswer(markdown, isDeepSeek ? DeepSeekCost.FormatFooter(root, requestStarted) : null);
                }

                throw new AiTutorException("AI Tutor returned no explanation. Try a new capture.");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AiTutorException("AI Tutor timed out after 30 seconds. Try a new capture.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new AiTutorException("AI Tutor could not read the local key file or API response.");
            }
            catch (HttpRequestException)
            {
                throw new AiTutorException("AI Tutor could not reach the API. Check the connection and base URL.");
            }
            catch (JsonException)
            {
                throw new AiTutorException("AI Tutor received an invalid JSON response.");
            }
        }

        private static string ReadAnswer(JsonElement choice)
        {
            if (choice.TryGetProperty("finish_reason", out var finishReason) &&
                finishReason.ValueKind == JsonValueKind.String && finishReason.GetString() == "length")
            {
                throw new AiTutorException("AI Tutor reached its response limit. Try selecting a smaller region.");
            }

            if (choice.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object &&
                    message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(content.GetString()))
            {
                return content.GetString();
            }

            throw new AiTutorException("AI Tutor returned no explanation. Try a new capture.");
        }

        public void Dispose() => _http.Dispose();
    }

    public sealed record AiTutorAnswer(string Markdown, string CostFooter)
    {
        public string GetCachedFooter() => CostFooter == null ? null : DeepSeekCost.CachedFooter;
    }
}
