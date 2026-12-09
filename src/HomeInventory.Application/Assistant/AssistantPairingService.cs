using System.Globalization;
using System.Security.Cryptography;
using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Códigos de vinculación de 6 dígitos generados en Ajustes. Viven solo en
/// memoria, vencen a los 10 minutos, son de un solo uso y limitan los intentos
/// por chat y usuario para evitar fuerza bruta.
/// </summary>
public sealed class AssistantPairingService
{
    public const int code_length = 6;
    public const int maximum_attempts = 5;
    public static readonly TimeSpan code_lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan attempt_window = TimeSpan.FromMinutes(1);

    private readonly object _sync = new();
    private readonly Dictionary<string, AttemptWindow> _attempts = new(StringComparer.Ordinal);

    private PairingCode? _current;

    public DateTimeOffset? ExpiresAt
    {
        get
        {
            lock (_sync)
            {
                return _current?.ExpiresAt;
            }
        }
    }

    public string GenerateCode(Guid linked_user_id, DateTimeOffset now)
    {
        if (linked_user_id == Guid.Empty)
        {
            throw new ArgumentException(
                "La cuenta vinculada es obligatoria.",
                nameof(linked_user_id));
        }

        var code = RandomNumberGenerator
            .GetInt32(0, 1_000_000)
            .ToString("D6", CultureInfo.InvariantCulture);
        lock (_sync)
        {
            _current = new PairingCode(
                code,
                linked_user_id,
                now.Add(code_lifetime),
                Used: false);
        }

        return code;
    }

    public void RevokeCode()
    {
        lock (_sync)
        {
            _current = null;
        }
    }

    public Result<Guid> Redeem(
        long chat_id,
        long user_id,
        string? code,
        DateTimeOffset now)
    {
        var normalized = NormalizeCode(code);
        lock (_sync)
        {
            PruneAttempts(now);
            if (!RegisterAttempt(chat_id, user_id, now))
            {
                return Result<Guid>.Failure(AssistantErrors.PairingRateLimited);
            }

            if (_current is null || normalized.Length != code_length)
            {
                return Result<Guid>.Failure(AssistantErrors.PairingInvalid);
            }

            if (_current.Used)
            {
                return Result<Guid>.Failure(AssistantErrors.PairingUsed);
            }

            if (now >= _current.ExpiresAt)
            {
                return Result<Guid>.Failure(AssistantErrors.PairingExpired);
            }

            if (!string.Equals(normalized, _current.Code, StringComparison.Ordinal))
            {
                return Result<Guid>.Failure(AssistantErrors.PairingInvalid);
            }

            _current = _current with { Used = true };
            return Result<Guid>.Success(_current.LinkedUserId);
        }
    }

    private bool RegisterAttempt(long chat_id, long user_id, DateTimeOffset now)
    {
        var key =
            chat_id.ToString(CultureInfo.InvariantCulture) + ":" +
            user_id.ToString(CultureInfo.InvariantCulture);
        if (_attempts.TryGetValue(key, out var window))
        {
            if (now - window.StartedAt >= attempt_window)
            {
                window = new AttemptWindow(now, 0);
            }

            if (window.Count >= maximum_attempts)
            {
                return false;
            }

            _attempts[key] = window with { Count = window.Count + 1 };
            return true;
        }

        _attempts[key] = new AttemptWindow(now, 1);
        return true;
    }

    private void PruneAttempts(DateTimeOffset now)
    {
        if (_attempts.Count < 1000)
        {
            return;
        }

        foreach (var key in _attempts
            .Where(entry => now - entry.Value.StartedAt >= attempt_window)
            .Select(entry => entry.Key)
            .ToArray())
        {
            _attempts.Remove(key);
        }
    }

    private static string NormalizeCode(string? code)
    {
        var trimmed = (code ?? string.Empty).Trim();
        var digits = new string(trimmed.Where(char.IsAsciiDigit).ToArray());
        return digits.Length == code_length ? digits : string.Empty;
    }

    private sealed record PairingCode(
        string Code,
        Guid LinkedUserId,
        DateTimeOffset ExpiresAt,
        bool Used);

    private sealed record AttemptWindow(DateTimeOffset StartedAt, int Count);
}
