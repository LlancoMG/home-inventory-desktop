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

        CodeChanged?.Invoke(this, EventArgs.Empty);
        return code;
    }

    public void RevokeCode()
    {
        lock (_sync)
        {
            _current = null;
        }

        CodeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Se dispara al generar, revocar o canjear un código. En modo nube la PC lo
    /// usa para publicar el código en la base y que el servidor lo reconozca.
    /// </summary>
    public event EventHandler? CodeChanged;

    public AssistantPairingSnapshot? Export()
    {
        lock (_sync)
        {
            return _current is null
                ? null
                : new AssistantPairingSnapshot(_current.Code, _current.LinkedUserId, _current.ExpiresAt, _current.Used);
        }
    }

    /// <summary>
    /// Toma el código publicado por otro proceso. No dispara <see cref="CodeChanged"/>
    /// para no volver a publicarlo en un ciclo.
    /// </summary>
    public void Import(AssistantPairingSnapshot? snapshot)
    {
        lock (_sync)
        {
            _current = snapshot is null || NormalizeCode(snapshot.Code).Length != code_length || snapshot.LinkedUserId == Guid.Empty
                ? null
                : new PairingCode(snapshot.Code, snapshot.LinkedUserId, snapshot.ExpiresAt, snapshot.Used);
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
            var linked_user_id = _current.LinkedUserId;
            ThreadPool.QueueUserWorkItem(_ => CodeChanged?.Invoke(this, EventArgs.Empty));
            return Result<Guid>.Success(linked_user_id);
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

/// <summary>Código de vinculación vigente, para compartirlo entre la PC y el servidor.</summary>
public sealed record AssistantPairingSnapshot(
    string Code,
    Guid LinkedUserId,
    DateTimeOffset ExpiresAt,
    bool Used);
