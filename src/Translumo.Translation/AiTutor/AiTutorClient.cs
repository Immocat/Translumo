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

        public async Task<AiTutorAnswer> StreamAsync(AiTutorProfile profile, string captureMessage, int maxCompletionTokens,
            Action<string> onDelta, CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var token = timeout.Token;

            var readingKey = true;
            try
            {
                var key = (await File.ReadAllTextAsync(profile.KeyFile, token).ConfigureAwait(false)).Trim();
                if (key.Length == 0 || key.AsSpan().ContainsAny(" \t\r\n"))
                {
                    throw new AiTutorException("The AI Tutor key file must contain one API key.", blocksProvider: true);
                }
                readingKey = false;

                using var request = new HttpRequestMessage(HttpMethod.Post, profile.Endpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                var isDeepSeek = profile.Choice == AiTutorModel.DeepSeekFlash;
                var payload = new Dictionary<string, object>
                {
                    ["model"] = profile.Model,
                    ["messages"] = new[]
                    {
                        new { role = "system", content = AiTutorPrompt.SystemMessage },
                        new { role = "user", content = captureMessage }
                    },
                    ["stream"] = true,
                    ["thinking"] = new { type = "disabled" },
                    [isDeepSeek ? "max_tokens" : "max_completion_tokens"] = maxCompletionTokens
                };
                if (isDeepSeek)
                {
                    payload["stream_options"] = new { include_usage = true };
                }
                request.Content = JsonContent.Create(payload);

                var requestStarted = DateTimeOffset.UtcNow;
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    var status = response.StatusCode;
                    var retryAfter = response.Headers.RetryAfter;
                    throw new AiTutorException(status switch
                    {
                        HttpStatusCode.Unauthorized when isDeepSeek =>
                            "DeepSeek authentication failed. Check the direct DeepSeek API key.",
                        HttpStatusCode.PaymentRequired when isDeepSeek =>
                            "DeepSeek reported insufficient API balance (HTTP 402). Check your DeepSeek account balance.",
                        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                            "AI Tutor authentication failed. Check the key, endpoint, and model access.",
                        HttpStatusCode.TooManyRequests => "AI Tutor was rate-limited. Try a new capture shortly.",
                        _ => $"AI Tutor returned HTTP {(int)status}."
                    }, retryable: status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)status >= 500,
                        blocksProvider: status is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or
                            HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden or HttpStatusCode.NotFound,
                        retryAfter: retryAfter?.Delta ?? retryAfter?.Date - DateTimeOffset.UtcNow);
                }

                await using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                var (markdown, usage) = await AiTutorStreamReader.ReadAsync(body, onDelta, token).ConfigureAwait(false);
                return new AiTutorAnswer(markdown, isDeepSeek ? DeepSeekCost.FormatFooter(usage, requestStarted) : null);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AiTutorException("AI Tutor timed out after 30 seconds. Try a new capture.", retryable: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw readingKey
                    ? new AiTutorException("AI Tutor could not read the local key file.", blocksProvider: true)
                    : new AiTutorException("AI Tutor could not read the API response.", retryable: true);
            }
            catch (HttpRequestException)
            {
                throw new AiTutorException("AI Tutor could not reach the API. Check the connection and base URL.", retryable: true);
            }
            catch (JsonException)
            {
                throw new AiTutorException("AI Tutor received an invalid stream response.");
            }
        }

        public void Dispose() => _http.Dispose();
    }

    public sealed record AiTutorAnswer(string Markdown, string CostFooter)
    {
        public string GetCachedFooter() => CostFooter == null ? null : DeepSeekCost.CachedFooter;
    }
}
