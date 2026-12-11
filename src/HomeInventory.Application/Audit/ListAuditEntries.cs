using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Audit;

/// <summary>
/// Filtros del visor de auditoría. Las fechas son inclusivas; el texto busca
/// en el nombre de la entidad y en los cambios. <c>Offset</c> saltea los
/// registros más nuevos ya mostrados, para pedir la página siguiente.
/// </summary>
public sealed record ListAuditEntriesQuery(
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    string? EntityType = null,
    Guid? UserId = null,
    string? Text = null,
    int Limit = ListAuditEntriesHandler.default_limit,
    int Offset = 0);

public sealed record AuditEntryDto(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    Guid? UserId,
    string UserName,
    string EntityType,
    string EntityTypeName,
    Guid EntityId,
    string EntityName,
    AuditAction Action,
    string ActionName,
    IReadOnlyList<AuditFieldChange> Changes)
{
    /// <summary>Resumen de una línea: «Nombre: «a» → «b»; Cantidad: …».</summary>
    public string Summary => Changes.Count == 0
        ? string.Empty
        : string.Join("; ", Changes.Select(change => change.OldValue is null
            ? $"{AuditNames.Field(change.Field)}: {change.NewValue}"
            : $"{AuditNames.Field(change.Field)}: {change.OldValue} → {change.NewValue}"));
}

/// <summary>
/// Lista los registros de auditoría del hogar, del más nuevo al más viejo.
/// Solo un administrador puede verlos.
/// </summary>
public sealed class ListAuditEntriesHandler
{
    public const int default_limit = 200;
    public const int max_limit = 1000;

    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;

    public ListAuditEntriesHandler(IAppDbContext db_context, ICurrentUser current_user)
    {
        _db_context = db_context;
        _current_user = current_user;
    }

    public async Task<Result<IReadOnlyList<AuditEntryDto>>> HandleAsync(
        ListAuditEntriesQuery query,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!RolePolicy.CanManageHousehold(_current_user.Role))
        {
            return Result<IReadOnlyList<AuditEntryDto>>.Failure(RolePolicy.AdministratorRequired);
        }

        var entries = _db_context.AuditEntries.AsNoTracking();
        if (query.FromUtc is { } from_utc)
        {
            entries = entries.Where(entry => entry.OccurredAtUtc >= from_utc);
        }

        if (query.ToUtc is { } to_utc)
        {
            entries = entries.Where(entry => entry.OccurredAtUtc <= to_utc);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityType))
        {
            var entity_type = query.EntityType.Trim();
            entries = entries.Where(entry => entry.EntityType == entity_type);
        }

        if (query.UserId is { } user_id)
        {
            entries = entries.Where(entry => entry.UserId == user_id);
        }

        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            var text = query.Text.Trim();
            entries = entries.Where(entry => entry.EntityName.Contains(text) || entry.Changes.Contains(text));
        }

        var limit = Math.Clamp(query.Limit, 1, max_limit);
        var rows = await entries
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Skip(Math.Max(query.Offset, 0))
            .Take(limit)
            .ToListAsync(cancellation_token);

        // Las cuentas borradas siguen apareciendo con su nombre en el historial.
        var user_ids = rows.Where(row => row.UserId is not null).Select(row => row.UserId!.Value).Distinct().ToList();
        var household_id = _db_context.HouseholdId;
        var user_names = await _db_context.UserAccounts
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => user.HouseholdId == household_id && user_ids.Contains(user.Id))
            .Select(user => new { user.Id, user.DisplayName })
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellation_token);

        var result = rows
            .Select(row => new AuditEntryDto(
                row.Id,
                row.OccurredAtUtc,
                row.UserId,
                row.UserId is { } id && user_names.TryGetValue(id, out var name) ? name : AuditNames.system_user,
                row.EntityType,
                AuditNames.EntityType(row.EntityType),
                row.EntityId,
                row.EntityName,
                row.Action,
                AuditNames.Action(row.Action),
                AuditChanges.Deserialize(row.Changes)))
            .ToList();

        return Result<IReadOnlyList<AuditEntryDto>>.Success(result);
    }
}

/// <summary>Nombres en español para mostrar tipos, acciones y campos auditados.</summary>
public static class AuditNames
{
    public const string system_user = "Sistema";

    private static readonly Dictionary<string, string> entity_types = new(StringComparer.Ordinal)
    {
        ["Household"] = "Hogar",
        ["Space"] = "Espacio",
        ["SpaceWall"] = "Pared",
        ["SpaceDoor"] = "Puerta",
        ["Category"] = "Categoría",
        ["CategoryField"] = "Campo de categoría",
        ["Item"] = "Artículo",
        ["StockLot"] = "Lote",
        ["StockMovement"] = "Movimiento de stock",
        ["Contact"] = "Contacto",
        ["Loan"] = "Préstamo",
        ["AlertSettings"] = "Ajustes de avisos",
        ["Attachment"] = "Adjunto",
        ["UserAccount"] = "Cuenta",
        ["UserPreference"] = "Preferencias"
    };

    private static readonly Dictionary<string, string> fields = new(StringComparer.Ordinal)
    {
        ["Name"] = "Nombre",
        ["DisplayName"] = "Nombre visible",
        ["Username"] = "Usuario",
        ["PasswordHash"] = "Contraseña",
        ["PasswordChangedAtUtc"] = "Contraseña cambiada",
        ["Role"] = "Rol",
        ["Description"] = "Descripción",
        ["Quantity"] = "Cantidad",
        ["Unit"] = "Unidad",
        ["MinimumStock"] = "Stock mínimo",
        ["PurchasePrice"] = "Precio de compra",
        ["Barcode"] = "Código de barras",
        ["Brand"] = "Marca",
        ["Tags"] = "Etiquetas",
        ["CategoryId"] = "Categoría",
        ["SpaceId"] = "Espacio",
        ["ParentId"] = "Contenedor",
        ["ItemId"] = "Artículo",
        ["ExpiryDate"] = "Vencimiento",
        ["Type"] = "Tipo",
        ["Reason"] = "Motivo",
        ["Label"] = "Etiqueta",
        ["Theme"] = "Tema",
        ["Language"] = "Idioma"
    };

    public static IReadOnlyCollection<string> EntityTypes => entity_types.Keys;

    public static string EntityType(string entity_type) =>
        entity_types.TryGetValue(entity_type, out var name) ? name : entity_type;

    public static string Field(string field) =>
        fields.TryGetValue(field, out var name) ? name : field;

    public static string Action(AuditAction action) => action switch
    {
        AuditAction.Created => "Creación",
        AuditAction.Updated => "Modificación",
        AuditAction.Deleted => "Eliminación",
        _ => action.ToString()
    };
}
