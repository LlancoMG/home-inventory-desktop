using System.Globalization;
using System.Text;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Formato visual único de los mensajes del asistente. Los textos de
/// <see cref="AssistantReply"/> se envían como HTML de Telegram: todo dato que
/// venga del usuario, del inventario o del modelo se escapa con
/// <see cref="Escape"/> para que un nombre con «&lt;» o «&amp;» no rompa el mensaje.
/// Los íconos siguen una convención fija para que el estado se entienda de un
/// vistazo: ✅ hecho, ❓ pregunta, ⚠️ aviso o error recuperable, ❌ cancelado.
/// </summary>
public static class AssistantText
{
    public const string icon_success = "✅";
    public const string icon_question = "❓";
    public const string icon_warning = "⚠️";
    public const string icon_cancelled = "❌";
    public const string icon_info = "ℹ️";
    public const string icon_item = "📦";
    public const string icon_location = "📍";
    public const string icon_category = "🏷️";
    public const string icon_quantity = "🔢";
    public const string icon_expiry = "📅";
    public const string icon_brand = "🏭";
    public const string icon_barcode = "🔖";
    public const string icon_details = "📝";
    public const string icon_search = "🔎";
    public const string icon_photo = "📸";
    public const string icon_voice = "🎙️";
    public const string icon_delete = "🗑️";
    public const string icon_move = "🚚";
    public const string icon_meal = "🍽️";
    public const string icon_low_stock = "📉";
    public const string icon_new = "🆕";
    public const string icon_add = "➕";
    public const string icon_duplicate = "♻️";
    public const string icon_lots = "🧾";
    public const string icon_estimated = "≈";

    public const string save_label = "✅ Guardar";
    public const string cancel_label = "❌ Cancelar";
    public const string change_destination_label = "📍 Cambiar destino";
    public const string search_destination_label = "🔎 Buscar otro espacio";
    public const string skip_label = "⏭️ Omitir";
    public const string finish_label = "🏁 Terminar";
    public const string confirm_delete_label = "🗑️ Sí, eliminar";
    public const string confirm_move_label = "🚚 Sí, mover";
    public const string retry_label = "🔁 Reintentar";
    public const string add_to_existing_label = "➕ Sumar al existente";
    public const string create_new_label = "🆕 Crear nuevo";
    public const string skip_item_label = "⏭️ Omitir este";
    public const string next_page_label = "➡️ Ver más";
    public const string previous_page_label = "⬅️ Anteriores";
    public const string rename_label = "✏️ Cambiar nombre";
    public const string back_label = "↩️ Volver";
    public const string icon_rename = "✏️";
    public const string icon_loan = "🤝";
    public const string icon_contact = "👤";
    public const string confirm_lend_label = "🤝 Sí, prestar";
    public const string change_contact_label = "👤 Cambiar contacto";
    public const string change_return_date_label = "📅 Cambiar fecha";
    public const string icon_return = "↩️";
    public const string icon_overdue = "⏰";
    public const string confirm_return_label = "✅ Sí, devuelto";
    public const string other_place_label = "📍 Guardar en otro lugar";
    public const string register_return_label = "↩️ Registrar devolución";
    public const string each_place_label = "🗂️ Elegir lugar de cada uno";
    public const string with_existing_label = "📦 Junto al existente";

    public const string cancel_hint = "Para salir en cualquier momento enviá /cancelar.";

    /// <summary>Escapa un dato para insertarlo en un mensaje HTML de Telegram.</summary>
    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length + 8);
        foreach (var character in value)
        {
            builder.Append(character switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                _ => character.ToString()
            });
        }

        return builder.ToString();
    }

    public static string Bold(string? value) => $"<b>{Escape(value)}</b>";

    public static string Italic(string? value) => $"<i>{Escape(value)}</i>";

    /// <summary>Encabezado del mensaje: ícono de estado y título en negrita.</summary>
    public static string Title(string icon, string title) => $"{icon} {Bold(title)}";

    /// <summary>Línea de dato: «📍 Destino: Cocina › Heladera».</summary>
    public static string Field(string icon, string label, string? value) =>
        $"{icon} {Escape(label)}: {Bold(value)}";

    public static string Hint(string text) => Italic(text);

    /// <summary>Mensaje de error o aviso listo para enviar.</summary>
    public static string Warning(string message) =>
        $"{icon_warning} {Escape(message)}";

    public static string Done(string title) => Title(icon_success, title);

    public static string Question(string question) => Title(icon_question, question);

    public static string Cancelled(string detail) =>
        $"{Title(icon_cancelled, "Operación cancelada")}\n{Escape(detail)}";

    /// <summary>
    /// Ruta legible de un espacio. Las rutas del inventario usan «&gt;»; se
    /// muestran con «›» para que se lean mejor en el chat.
    /// </summary>
    public static string Path(string? path) =>
        Escape((path ?? string.Empty).Replace(" > ", " › ", StringComparison.Ordinal));

    public static string BoldPath(string? path) => $"<b>{Path(path)}</b>";

    public static string Quantity(decimal quantity, UnitOfMeasure unit)
    {
        var number = quantity.ToString("0.##", CultureInfo.GetCultureInfo("es-AR"));
        return $"{number} {UnitLabel(unit, quantity)}";
    }

    public static string Date(DateOnly date) =>
        date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string UnitLabel(UnitOfMeasure unit, decimal quantity = 1m)
    {
        var is_singular = quantity == 1m;
        return unit switch
        {
            UnitOfMeasure.Unit => is_singular ? "unidad" : "unidades",
            UnitOfMeasure.Kilogram => "kg",
            UnitOfMeasure.Gram => "g",
            UnitOfMeasure.Liter => "L",
            UnitOfMeasure.Milliliter => "ml",
            UnitOfMeasure.Package => is_singular ? "paquete" : "paquetes",
            _ => unit.ToString()
        };
    }

    /// <summary>Plural simple para contadores: «1 artículo», «3 artículos».</summary>
    public static string Count(int count, string singular, string plural) =>
        $"{count} {(count == 1 ? singular : plural)}";

    public static AssistantButton Action(string label, string callback_data) =>
        new(label, callback_data, AssistantButtonKind.Action);

    public static AssistantButton Option(string label, string callback_data) =>
        new(ShortenLabel(label), callback_data);

    /// <summary>
    /// Acorta la etiqueta de un botón. Telegram corta las etiquetas largas sin
    /// aviso; se prefiere cortar con «…» para que se note.
    /// </summary>
    public static string ShortenLabel(string value, int maximum_length = 40)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= maximum_length
            ? trimmed
            : trimmed[..(maximum_length - 1)].TrimEnd() + "…";
    }

    /// <summary>
    /// Convierte un texto HTML del asistente en texto plano. Se usa como
    /// respaldo si Telegram rechaza el formato de un mensaje.
    /// </summary>
    public static string ToPlainText(string html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(html.Length);
        var inside_tag = false;
        foreach (var character in html)
        {
            if (character == '<')
            {
                inside_tag = true;
                continue;
            }

            if (character == '>' && inside_tag)
            {
                inside_tag = false;
                continue;
            }

            if (!inside_tag)
            {
                builder.Append(character);
            }
        }

        return builder.ToString()
            .Replace("&lt;", "<", StringComparison.Ordinal)
            .Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&quot;", "\"", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal);
    }
}
