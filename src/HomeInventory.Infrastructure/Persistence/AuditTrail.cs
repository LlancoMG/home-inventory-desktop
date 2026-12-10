using System.Collections;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using HomeInventory.Application.Audit;
using HomeInventory.Domain.Audit;
using HomeInventory.Domain.Common;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HomeInventory.Infrastructure.Persistence;

/// <summary>
/// Arma los registros de auditoría a partir de los cambios pendientes del
/// contexto. Se llama dentro del mismo guardado, así el cambio y su registro
/// se confirman o se descartan juntos.
/// </summary>
internal static class AuditTrail
{
    public const int max_value_length = 200;
    public const string hidden_value = "(cambiada)";

    // Campos que cambian solos en cada guardado o inicio de sesión: anotarlos
    // llenaría la auditoría de ruido sin decir nada del cambio real.
    private static readonly HashSet<string> ignored_fields =
    [
        nameof(Entity.Id),
        nameof(Entity.HouseholdId),
        nameof(Entity.CreatedAtUtc),
        nameof(Entity.UpdatedAtUtc),
        nameof(Entity.CreatedByUserId),
        nameof(Entity.UpdatedByUserId),
        nameof(Entity.Version),
        nameof(Entity.DeletedAtUtc),
        nameof(UserAccount.NormalizedUsername),
        nameof(UserAccount.FailedLoginAttempts),
        nameof(UserAccount.LockoutEndUtc),
        nameof(UserAccount.LastLoginAtUtc)
    ];

    // Nunca se guarda el valor de estos campos, ni el anterior ni el nuevo.
    private static readonly HashSet<string> secret_fields =
    [
        nameof(UserAccount.PasswordHash)
    ];

    // Los avisos los genera la app y cambian al leerlos: no son cambios de datos.
    private static readonly HashSet<Type> ignored_types =
    [
        typeof(Notification)
    ];

    private static readonly JsonSerializerOptions list_options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly string[] name_properties = ["Name", "DisplayName", "Label", "Title"];

    public static List<AuditEntry> Collect(ChangeTracker change_tracker, Guid? user_id, DateTimeOffset occurred_at_utc)
    {
        ArgumentNullException.ThrowIfNull(change_tracker);
        var audit_entries = new List<AuditEntry>();
        foreach (var entry in change_tracker.Entries<Entity>())
        {
            if (ignored_types.Contains(entry.Entity.GetType()))
            {
                continue;
            }

            var audit_entry = entry.State switch
            {
                EntityState.Added => Build(entry, AuditAction.Created, CollectCreated(entry), user_id, occurred_at_utc),
                EntityState.Deleted => Build(entry, AuditAction.Deleted, [], user_id, occurred_at_utc),
                EntityState.Modified => BuildModified(entry, user_id, occurred_at_utc),
                _ => null
            };
            if (audit_entry is not null)
            {
                audit_entries.Add(audit_entry);
            }
        }

        return audit_entries;
    }

    private static AuditEntry? BuildModified(EntityEntry<Entity> entry, Guid? user_id, DateTimeOffset occurred_at_utc)
    {
        var changes = CollectModified(entry);
        var deleted_property = entry.Property(nameof(Entity.DeletedAtUtc));
        var was_soft_deleted = deleted_property.OriginalValue is null && deleted_property.CurrentValue is not null;
        if (was_soft_deleted)
        {
            return Build(entry, AuditAction.Deleted, changes, user_id, occurred_at_utc);
        }

        // Un guardado que solo tocó campos ignorados (un inicio de sesión, por ejemplo) no se registra.
        return changes.Count == 0 ? null : Build(entry, AuditAction.Updated, changes, user_id, occurred_at_utc);
    }

    private static List<AuditFieldChange> CollectCreated(EntityEntry<Entity> entry) =>
        AuditedProperties(entry)
            .Select(property => new AuditFieldChange(
                property.Metadata.Name,
                null,
                FormatValue(property.Metadata.Name, property.CurrentValue)))
            .Where(change => change.NewValue is not null)
            .ToList();

    private static List<AuditFieldChange> CollectModified(EntityEntry<Entity> entry)
    {
        var changes = new List<AuditFieldChange>();
        foreach (var property in AuditedProperties(entry).Where(property => property.IsModified))
        {
            var old_value = FormatRaw(property.OriginalValue);
            var new_value = FormatRaw(property.CurrentValue);
            if (string.Equals(old_value, new_value, StringComparison.Ordinal))
            {
                continue;
            }

            var field = property.Metadata.Name;
            changes.Add(secret_fields.Contains(field)
                ? new AuditFieldChange(field, null, hidden_value)
                : new AuditFieldChange(field, Truncate(old_value), Truncate(new_value)));
        }

        return changes;
    }

    private static IEnumerable<PropertyEntry> AuditedProperties(EntityEntry<Entity> entry) =>
        entry.Properties.Where(property =>
            !property.Metadata.IsShadowProperty() && !ignored_fields.Contains(property.Metadata.Name));

    private static AuditEntry Build(
        EntityEntry<Entity> entry,
        AuditAction action,
        List<AuditFieldChange> changes,
        Guid? user_id,
        DateTimeOffset occurred_at_utc) =>
        AuditEntry.Create(
            entry.Entity.HouseholdId,
            occurred_at_utc,
            user_id,
            entry.Entity.GetType().Name,
            entry.Entity.Id,
            ReadName(entry),
            action,
            AuditChanges.Serialize(changes));

    private static string? ReadName(EntityEntry<Entity> entry)
    {
        foreach (var name in name_properties)
        {
            var property = entry.Metadata.FindProperty(name);
            if (property is not null && property.ClrType == typeof(string))
            {
                // Al borrar se muestra el nombre que tenía, no uno editado en el mismo guardado.
                var value = entry.State == EntityState.Deleted
                    ? entry.Property(name).OriginalValue
                    : entry.Property(name).CurrentValue;
                return value as string;
            }
        }

        return null;
    }

    private static string? FormatValue(string field, object? value) =>
        secret_fields.Contains(field) ? (value is null ? null : hidden_value) : Truncate(FormatRaw(value));

    internal static string? FormatRaw(object? value) => value switch
    {
        null => null,
        string text => text,
        DateTimeOffset date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        bool flag => flag ? "Sí" : "No",
        Enum enum_value => enum_value.ToString(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        IEnumerable sequence => JsonSerializer.Serialize(sequence, list_options),
        _ => value.ToString()
    };

    private static string? Truncate(string? value) =>
        value is null || value.Length <= max_value_length ? value : string.Concat(value.AsSpan(0, max_value_length - 1), "…");
}
