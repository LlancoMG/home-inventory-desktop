using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HomeInventory.Application.Audit;

/// <summary>Un campo cambiado: valor anterior y nuevo ya convertidos a texto.</summary>
public sealed record AuditFieldChange(
    [property: JsonPropertyName("field")] string Field,
    [property: JsonPropertyName("old")] string? OldValue,
    [property: JsonPropertyName("new")] string? NewValue);

/// <summary>
/// Formato con que se guarda la lista de cambios de un registro de auditoría.
/// </summary>
public static class AuditChanges
{
    private static readonly JsonSerializerOptions options = new()
    {
        // Sin escapar acentos: el texto guardado se lee y se busca tal cual.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Serialize(IReadOnlyList<AuditFieldChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return JsonSerializer.Serialize(changes, options);
    }

    /// <summary>Lee la lista guardada; un texto vacío o dañado se muestra como sin detalle.</summary>
    public static IReadOnlyList<AuditFieldChange> Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<AuditFieldChange>>(json, options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
