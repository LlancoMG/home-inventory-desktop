using System.Globalization;

namespace HomeInventory.Application.Assistant;

public sealed record AssistantRateLimitDecision(
    bool Allowed,
    string? Message = null,
    TimeSpan RetryAfter = default)
{
    public static AssistantRateLimitDecision Allow() => new(true);

    public static AssistantRateLimitDecision Deny(string message, TimeSpan retry_after) =>
        new(false, message, retry_after);
}

/// <summary>
/// Límites por usuario en memoria: 20 mensajes por minuto, 200 por día y 10
/// fotos por día. Se reinician solos y no dependen de la base ni de la red.
/// </summary>
public sealed class AssistantRateLimiter
{
    public const int messages_per_minute = 20;
    public const int messages_per_day = 200;
    public const int photos_per_day = 10;
    public const int audios_per_day = 10;

    private readonly object _sync = new();
    private readonly Dictionary<long, UsageWindow> _usage = new();

    public AssistantRateLimitDecision Check(
        long user_id,
        bool is_photo,
        DateTimeOffset now,
        bool is_voice = false)
    {
        lock (_sync)
        {
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var window = _usage.TryGetValue(user_id, out var stored)
                ? stored
                : new UsageWindow(now, today, 0, 0, 0, 0);

            if (now - window.MinuteStartedAt >= TimeSpan.FromMinutes(1))
            {
                window = window with
                {
                    MinuteStartedAt = now,
                    MinuteCount = 0
                };
            }

            if (window.Day != today)
            {
                window = window with
                {
                    Day = today,
                    DayCount = 0,
                    PhotoCount = 0,
                    AudioCount = 0
                };
            }

            if (window.MinuteCount >= messages_per_minute)
            {
                var retry = TimeSpan.FromMinutes(1) - (now - window.MinuteStartedAt);
                return AssistantRateLimitDecision.Deny(
                    "Enviaste demasiados mensajes seguidos. Esperá unos segundos.",
                    retry < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : retry);
            }

            if (window.DayCount >= messages_per_day)
            {
                return AssistantRateLimitDecision.Deny(
                    "Alcanzaste el límite de 200 mensajes por día.",
                    UntilNextDay(now));
            }

            if (is_photo && window.PhotoCount >= photos_per_day)
            {
                return AssistantRateLimitDecision.Deny(
                    "Alcanzaste el límite de 10 fotos por día.",
                    UntilNextDay(now));
            }

            if (is_voice && window.AudioCount >= audios_per_day)
            {
                return AssistantRateLimitDecision.Deny(
                    "Alcanzaste el límite de 10 notas de voz por día.",
                    UntilNextDay(now));
            }

            _usage[user_id] = window with
            {
                MinuteCount = window.MinuteCount + 1,
                DayCount = window.DayCount + 1,
                PhotoCount = window.PhotoCount + (is_photo ? 1 : 0),
                AudioCount = window.AudioCount + (is_voice ? 1 : 0)
            };
            return AssistantRateLimitDecision.Allow();
        }
    }

    public void Reset(long user_id)
    {
        lock (_sync)
        {
            _usage.Remove(user_id);
        }
    }

    public int MessagesToday(long user_id, DateTimeOffset now)
    {
        lock (_sync)
        {
            return _usage.TryGetValue(user_id, out var window) &&
                window.Day == DateOnly.FromDateTime(now.UtcDateTime)
                ? window.DayCount
                : 0;
        }
    }

    public string Describe(long user_id, DateTimeOffset now) =>
        MessagesToday(user_id, now).ToString(CultureInfo.InvariantCulture) +
        "/" +
        messages_per_day.ToString(CultureInfo.InvariantCulture) +
        " mensajes hoy";

    private static TimeSpan UntilNextDay(DateTimeOffset now)
    {
        var next_day = new DateTimeOffset(
            now.UtcDateTime.Date.AddDays(1),
            TimeSpan.Zero);
        var remaining = next_day - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.FromDays(1);
    }

    private sealed record UsageWindow(
        DateTimeOffset MinuteStartedAt,
        DateOnly Day,
        int MinuteCount,
        int DayCount,
        int PhotoCount,
        int AudioCount);
}
