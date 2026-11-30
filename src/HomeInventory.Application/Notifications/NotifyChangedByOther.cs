using System.Globalization;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Notifications;

/// <summary>Cambios de un artículo que se avisan a los demás miembros del hogar.</summary>
public enum ItemChangeAction
{
    Moved,
    Deleted,
    StockAdded,
    StockRemoved,
    StockAdjusted,
    StockTransferred
}

/// <summary>
/// Crea avisos <c>ChangedByOther</c> para el resto del hogar cuando un usuario
/// mueve, elimina o cambia la cantidad de un artículo. Los avisos se agrupan por
/// artículo, autor y día para no saturar; el autor nunca recibe su propio aviso.
/// Se invoca antes del <c>SaveChangesAsync</c> de la mutación para que el cambio
/// y el aviso se guarden en la misma transacción.
/// </summary>
public static class ChangedByOtherNotifications
{
    public static async Task<int> NotifyItemChangedAsync(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock,
        Guid item_id,
        ItemChangeAction action,
        CancellationToken cancellation_token = default)
    {
        if (current_user.UserId == Guid.Empty)
        {
            return 0;
        }

        var recipients = await db_context.UserAccounts
            .AsNoTracking()
            .Where(user => user.Id != current_user.UserId)
            .Select(user => new { user.Id })
            .ToListAsync(cancellation_token);

        if (recipients.Count == 0)
        {
            return 0;
        }

        var item_name = await db_context.Items
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.Id == item_id)
            .Select(item => item.Name)
            .FirstOrDefaultAsync(cancellation_token) ?? "un artículo";

        var actor_name = await db_context.UserAccounts
            .AsNoTracking()
            .Where(user => user.Id == current_user.UserId)
            .Select(user => user.DisplayName)
            .FirstOrDefaultAsync(cancellation_token);
        if (string.IsNullOrWhiteSpace(actor_name))
        {
            actor_name = "Otro usuario";
        }

        var now = clock.UtcNow;
        var period = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var message = $"{actor_name} {Describe(action)} «{item_name}».";
        var created_count = 0;

        foreach (var recipient in recipients)
        {
            var dedupe_key =
                $"ChangedByOther:Item:{item_id:N}:{current_user.UserId:N}:{recipient.Id:N}:{period}";
            var already_exists =
                db_context.Notifications.Local.Any(
                    notification => notification.DedupeKey == dedupe_key) ||
                await db_context.Notifications
                    .AsNoTracking()
                    .AnyAsync(
                        notification => notification.DedupeKey == dedupe_key,
                        cancellation_token);
            if (already_exists)
            {
                continue;
            }

            var creation = Notification.Create(
                current_user.HouseholdId,
                NotificationType.ChangedByOther,
                Notification.DefaultSeverityFor(NotificationType.ChangedByOther),
                "Cambio de otro usuario",
                message,
                "Item",
                item_id,
                dedupe_key,
                recipient.Id);
            if (!creation.IsSuccess)
            {
                return created_count;
            }

            await db_context.Notifications.AddAsync(creation.Value!, cancellation_token);
            created_count++;
        }

        return created_count;
    }

    private static string Describe(ItemChangeAction action) =>
        action switch
        {
            ItemChangeAction.Moved => "movió de espacio",
            ItemChangeAction.Deleted => "eliminó",
            ItemChangeAction.StockAdded => "agregó stock de",
            ItemChangeAction.StockRemoved => "retiró stock de",
            ItemChangeAction.StockAdjusted => "ajustó la cantidad de",
            ItemChangeAction.StockTransferred => "transfirió stock de",
            _ => "cambió"
        };
}
