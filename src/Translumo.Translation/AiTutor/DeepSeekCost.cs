using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Translumo.Translation.AiTutor
{
    internal static class DeepSeekCost
    {
        internal const string CachedFooter = "DeepSeek 费用 ¥0.0000（本地缓存）";

        // RMB per million tokens for deepseek-flash, as published on
        // https://api-docs.deepseek.com/zh-cn/quick_start/pricing/.
        private const decimal OffPeakCacheHit = 0.02m;
        private const decimal OffPeakCacheMiss = 1m;
        private const decimal OffPeakOutput = 4m;

        // National statutory dates for 2026 and 2027. Weekends are off-peak
        // under DeepSeek's schedule even when designated as make-up workdays.
        private static readonly HashSet<DateOnly> ChinaStatutoryHolidays =
        [
            new(2026, 1, 1), new(2026, 2, 16), new(2026, 2, 17), new(2026, 2, 18), new(2026, 2, 19),
            new(2026, 4, 5), new(2026, 5, 1), new(2026, 5, 2), new(2026, 6, 19), new(2026, 9, 25),
            new(2026, 10, 1), new(2026, 10, 2), new(2026, 10, 3),
            new(2027, 1, 1), new(2027, 2, 5), new(2027, 2, 6), new(2027, 2, 7), new(2027, 2, 8),
            new(2027, 4, 5), new(2027, 5, 1), new(2027, 5, 2), new(2027, 6, 9), new(2027, 9, 15),
            new(2027, 10, 1), new(2027, 10, 2), new(2027, 10, 3)
        ];

        internal static string FormatFooter(JsonElement response, DateTimeOffset requestStarted)
        {
            if (!response.TryGetProperty("usage", out var usage) ||
                !TryReadCount(usage, "completion_tokens", out var output) ||
                !TryReadPromptCounts(usage, out var cacheHit, out var cacheMiss))
            {
                return "DeepSeek 费用未知（缺少完整的 token 用量）";
            }

            var offPeakCost = (cacheHit * OffPeakCacheHit + cacheMiss * OffPeakCacheMiss + output * OffPeakOutput) / 1_000_000m;
            return IsPeak(requestStarted) switch
            {
                true => $"DeepSeek 费用约 {Money(offPeakCost * 2)}（高峰）",
                false => $"DeepSeek 费用约 {Money(offPeakCost)}（空闲）",
                null => $"DeepSeek 费用约 {Money(offPeakCost)}–{Money(offPeakCost * 2)}（节假日时段未确认）"
            };
        }

        private static bool? IsPeak(DateTimeOffset requestStarted)
        {
            var beijingTime = requestStarted.ToOffset(TimeSpan.FromHours(8));
            var date = DateOnly.FromDateTime(beijingTime.DateTime);
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ||
                beijingTime.Hour is not (>= 9 and < 12 or >= 14 and < 18) ||
                ChinaStatutoryHolidays.Contains(date))
            {
                return false;
            }

            return date.Year is 2026 or 2027 ? true : null;
        }

        private static bool TryReadPromptCounts(JsonElement usage, out long cacheHit, out long cacheMiss)
        {
            var hasHit = TryReadCount(usage, "prompt_cache_hit_tokens", out cacheHit) ||
                (usage.TryGetProperty("prompt_tokens_details", out var details) &&
                    TryReadCount(details, "cached_tokens", out cacheHit));
            var hasMiss = TryReadCount(usage, "prompt_cache_miss_tokens", out cacheMiss);
            if (!TryReadCount(usage, "prompt_tokens", out var prompt))
            {
                return hasHit && hasMiss;
            }

            if (hasHit && cacheHit <= prompt)
            {
                if (hasMiss && cacheMiss != prompt - cacheHit)
                {
                    return false;
                }
                cacheMiss = prompt - cacheHit;
                return true;
            }

            if (!hasHit && hasMiss && cacheMiss <= prompt)
            {
                cacheHit = prompt - cacheMiss;
                return true;
            }

            return false;
        }

        private static bool TryReadCount(JsonElement obj, string name, out long value)
        {
            value = 0;
            return obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var entry) &&
                entry.ValueKind == JsonValueKind.Number && entry.TryGetInt64(out value) && value >= 0;
        }

        private static string Money(decimal amount) => "¥" + amount.ToString("0.0000####", CultureInfo.InvariantCulture);
    }
}
