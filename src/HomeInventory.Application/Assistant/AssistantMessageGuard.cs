using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

public enum AssistantGuardOutcome
{
    Allowed,
    Paired,
    RateLimited,
    Rejected,
    Ignored
}

public sealed record AssistantGuardResult(
    AssistantGuardOutcome Outcome,
    AssistantChatAccess? Access = null,
    string? Message = null)
{
    public bool ShouldRespond =>
        Outcome is AssistantGuardOutcome.Paired
            or AssistantGuardOutcome.RateLimited
            or AssistantGuardOutcome.Rejected;
}

/// <summary>
/// Puerta de entrada de cada mensaje: lista blanca, vinculación, mención en
/// grupos y límites de uso. Se ejecuta antes de tocar el inventario o el modelo.
/// </summary>
public sealed class AssistantMessageGuard
{
    private readonly AssistantAccessService _access;
    private readonly AssistantPairingService _pairing;
    private readonly AssistantRateLimiter _rate_limiter;

    public AssistantMessageGuard(
        AssistantAccessService access,
        AssistantPairingService pairing,
        AssistantRateLimiter rate_limiter)
    {
        _access = access ?? throw new ArgumentNullException(nameof(access));
        _pairing = pairing ?? throw new ArgumentNullException(nameof(pairing));
        _rate_limiter = rate_limiter ?? throw new ArgumentNullException(nameof(rate_limiter));
    }

    public async Task<AssistantGuardResult> EvaluateAsync(
        AssistantInboundMessage message,
        DateTimeOffset now,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!_access.IsEnabled)
        {
            return new AssistantGuardResult(AssistantGuardOutcome.Ignored);
        }

        var access = _access.Find(message.ChatId);
        if (access is not null && access.UserId == message.UserId)
        {
            return EvaluateAuthorized(message, access, now);
        }

        if (access is not null)
        {
            // El chat ya está vinculado a otra cuenta: no se reemplaza desde el
            // chat ni se confirma si el remitente existe.
            return new AssistantGuardResult(AssistantGuardOutcome.Ignored);
        }

        var code = ExtractPairingCode(message.Text);
        if (code is null)
        {
            return new AssistantGuardResult(AssistantGuardOutcome.Ignored);
        }

        var redeemed = _pairing.Redeem(
            message.ChatId,
            message.UserId,
            code,
            now);
        if (redeemed.IsFailure)
        {
            return new AssistantGuardResult(
                AssistantGuardOutcome.Rejected,
                Message: AssistantText.Warning(redeemed.Error!.Message));
        }

        var is_group = message.ChatId < 0;
        var authorized = new AssistantChatAccess(
            message.ChatId,
            message.UserId,
            message.UserName,
            redeemed.Value,
            is_group,
            now);
        var saved = await _access.AuthorizeChatAsync(
            authorized,
            cancellation_token);
        if (saved.IsFailure)
        {
            return new AssistantGuardResult(
                AssistantGuardOutcome.Rejected,
                Message: AssistantText.Warning(saved.Error!.Message));
        }

        return new AssistantGuardResult(
            AssistantGuardOutcome.Paired,
            authorized,
            AssistantText.Done("Chat vinculado") + "\n" +
            "Ya podés consultar y cargar artículos. Enviá /ayuda para ver qué puedo hacer.");
    }

    private AssistantGuardResult EvaluateAuthorized(
        AssistantInboundMessage message,
        AssistantChatAccess access,
        DateTimeOffset now)
    {
        if (access.IsGroup)
        {
            if (!_access.AllowGroups)
            {
                return new AssistantGuardResult(
                    AssistantGuardOutcome.Rejected,
                    access,
                    AssistantText.Warning(AssistantErrors.GroupNotAllowed.Message));
            }

            if (!MentionsBot(message))
            {
                return new AssistantGuardResult(
                    AssistantGuardOutcome.Ignored,
                    access);
            }
        }

        var decision = _rate_limiter.Check(
            message.UserId,
            message.HasPhoto,
            now,
            message.HasVoice);
        if (!decision.Allowed)
        {
            return new AssistantGuardResult(
                AssistantGuardOutcome.RateLimited,
                access,
                decision.Message is null ? null : AssistantText.Warning(decision.Message));
        }

        return new AssistantGuardResult(AssistantGuardOutcome.Allowed, access);
    }

    private static bool MentionsBot(AssistantInboundMessage message)
    {
        if (message.HasCallback)
        {
            return true;
        }

        var text = (message.Text ?? string.Empty).Trim();
        return text.Contains('@') ||
            text.StartsWith('/');
    }

    private static string? ExtractPairingCode(string? text)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.All(char.IsAsciiDigit) && trimmed.Length == AssistantPairingService.code_length)
        {
            return trimmed;
        }

        var separator = trimmed.IndexOf(' ');
        var command = separator < 0 ? trimmed : trimmed[..separator];
        var at_index = command.IndexOf('@');
        if (at_index >= 0)
        {
            command = command[..at_index];
        }

        if (!string.Equals(command, "/vincular", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(command, "/start", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var argument = separator < 0 ? string.Empty : trimmed[(separator + 1)..].Trim();
        return argument.All(char.IsAsciiDigit) &&
            argument.Length == AssistantPairingService.code_length
            ? argument
            : null;
    }
}
