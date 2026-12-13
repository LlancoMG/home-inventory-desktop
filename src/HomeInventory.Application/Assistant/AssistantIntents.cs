using System.Globalization;
using System.Text;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Conjunto cerrado de intenciones que el asistente puede reconocer. El modelo
/// de lenguaje solo puede devolver uno de estos valores.
/// </summary>
public enum AssistantIntent
{
    FindItem,
    CheckStock,
    LoadFromPhoto,
    AddItem,
    DeleteItem,
    MoveItem,
    LendItem,
    ReturnLoan,
    ListLoans,
    SuggestMeals,
    ExpiringSoon,
    Notifications,
    Help,
    Cancel,
    Unknown
}

public sealed record AssistantCommand(
    AssistantIntent Intent,
    string Argument,
    bool IsCommand)
{
    public bool HasArgument => !string.IsNullOrWhiteSpace(Argument);
}

/// <summary>
/// Reconoce los comandos deterministas de Telegram sin llamar al modelo. El
/// texto libre queda como <see cref="AssistantIntent.Unknown"/> para que la
/// interpretación posterior decida si hace falta consultar a Gemini.
/// </summary>
public static class AssistantIntentParser
{
    public static AssistantCommand Parse(string? text)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0 || !trimmed.StartsWith('/'))
        {
            if (AssistantLoanPlanner.IsLoanRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.LendItem, trimmed, false);
            }

            if (AssistantLoanPlanner.IsReturnRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.ReturnLoan, trimmed, false);
            }

            if (AssistantLoanPlanner.IsLoanListRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.ListLoans, trimmed, false);
            }

            if (AssistantItemActionPlanner.IsDeleteRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.DeleteItem, trimmed, false);
            }

            if (AssistantItemActionPlanner.IsMoveRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.MoveItem, trimmed, false);
            }

            if (AssistantTextLoadPlanner.IsLoadRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.AddItem, trimmed, false);
            }

            if (AssistantMealPlanner.IsMealRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.SuggestMeals, trimmed, false);
            }

            if (AssistantExpiryPlanner.IsExpiryRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.ExpiringSoon, trimmed, false);
            }

            if (IsNotificationRequest(trimmed))
            {
                return new AssistantCommand(AssistantIntent.Notifications, trimmed, false);
            }

            return new AssistantCommand(AssistantIntent.Unknown, trimmed, false);
        }

        var separator = trimmed.IndexOf(' ');
        var command_token = separator < 0 ? trimmed : trimmed[..separator];
        var argument = separator < 0 ? string.Empty : trimmed[(separator + 1)..].Trim();

        var at_index = command_token.IndexOf('@');
        if (at_index >= 0)
        {
            // Telegram agrega @NombreDelBot cuando el comando se usa en un grupo.
            command_token = command_token[..at_index];
        }

        var intent = Normalize(command_token) switch
        {
            "/start" or "/ayuda" => AssistantIntent.Help,
            "/buscar" => AssistantIntent.FindItem,
            "/stock" => AssistantIntent.CheckStock,
            "/cargar" => AssistantIntent.LoadFromPhoto,
            "/nuevo" or "/agregar" or "/guardar" => AssistantIntent.AddItem,
            "/eliminar" or "/borrar" or "/quitar" => AssistantIntent.DeleteItem,
            "/mover" or "/trasladar" => AssistantIntent.MoveItem,
            "/prestar" or "/prestamo" => AssistantIntent.LendItem,
            "/prestamos" or "/prestados" => AssistantIntent.ListLoans,
            "/devolver" or "/devuelto" or "/devolucion" => AssistantIntent.ReturnLoan,
            "/comidas" or "/sugerencias" or "/cocinar" => AssistantIntent.SuggestMeals,
            "/vencimientos" or "/vence" or "/vencidos" => AssistantIntent.ExpiringSoon,
            "/avisos" or "/notificaciones" or "/alertas" or "/resumen" => AssistantIntent.Notifications,
            "/cancelar" => AssistantIntent.Cancel,
            _ => AssistantIntent.Unknown
        };

        return new AssistantCommand(intent, argument, true);
    }

    private static readonly HashSet<string> notification_words = new(StringComparer.Ordinal)
    {
        "aviso",
        "avisos",
        "notificacion",
        "notificaciones",
        "alerta",
        "alertas",
        "resumen"
    };

    /// <summary>
    /// «Mandame los avisos», «¿tengo notificaciones?» o «el resumen» piden los
    /// avisos pendientes ahora, sin esperar el horario de envío.
    /// </summary>
    public static bool IsNotificationRequest(string? text)
    {
        var words = Normalize(text ?? string.Empty)
            .Split([' ', ',', '.', '?', '¿', '!', '¡', ';', ':'], StringSplitOptions.RemoveEmptyEntries);
        return words.Length is > 0 and <= 8 && words.Any(notification_words.Contains);
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }
}
