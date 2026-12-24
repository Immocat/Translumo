using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Translumo.Infrastructure.Collections;

namespace Translumo.Processing.TextProcessing
{
    internal sealed class WindowsOcrTranslationCache(ILogger logger)
    {
        private const int Capacity = 20;
        private const int MaxPending = 4;
        private const int RetryDelayMs = 1000;

        private readonly object _sync = new();
        private readonly LimitedDictionary<FrameKey, string> _completed = new(Capacity, null);
        private readonly LimitedDictionary<FrameKey, long> _retryAfter = new(Capacity, null);
        private readonly Dictionary<FrameKey, Task<string>> _pending = new();

        public Task<string> GetOrStart(FrameKey key, Func<Task<string>> translate)
        {
            lock (_sync)
            {
                if (_completed.TryGetValue(key, out var translation))
                {
                    return Task.FromResult(translation);
                }
                if (_pending.TryGetValue(key, out var request))
                {
                    return request;
                }
                if (_pending.Count >= MaxPending ||
                    (_retryAfter.TryGetValue(key, out var retryAt) && Environment.TickCount64 < retryAt))
                {
                    return null;
                }

                // Keep the cache lock clear of provider code. The task uses the same lock to
                // record completion, so even a synchronous response cannot finish registration early.
                request = Task.Run(() => TranslateAsync(key, translate));
                _pending.Add(key, request);
                return request;
            }
        }

        private async Task<string> TranslateAsync(FrameKey key, Func<Task<string>> translate)
        {
            string translation = null;
            try
            {
                translation = await translate().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Windows OCR translation failed. The capture is eligible for retry.");
            }
            finally
            {
                lock (_sync)
                {
                    _pending.Remove(key);
                    if (string.IsNullOrWhiteSpace(translation))
                    {
                        _retryAfter[key] = Environment.TickCount64 + RetryDelayMs;
                    }
                    else
                    {
                        _retryAfter.Remove(key);
                        _completed[key] = translation;
                    }
                }
            }

            return translation;
        }

        internal readonly record struct FrameKey(string Text, string SourceLanguages, bool KeepFormatting);
    }
}
