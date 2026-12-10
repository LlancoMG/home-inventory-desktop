using System.Globalization;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Notifications;

public sealed record AlertEvaluationResult(
    int CreatedCount,
    int ReopenedCount,
    int ResolvedCount);

/// <summary>
/// Evalúa vencimientos, stock, garantías y préstamos para crear, mantener y
/// resolver las notificaciones internas. La clave de deduplicación hace que
/// una misma condición no genere avisos repetidos en cada evaluación.
/// </summary>
public sealed class EvaluateAlertsHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public EvaluateAlertsHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result<AlertEvaluationResult>> HandleAsync(
        CancellationToken cancellation_token = default)
    {
        var now = _clock.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var items = await _db_context.Items
            .AsNoTracking()
            .ToListAsync(cancellation_token);
        var categories = await _db_context.Categories
            .AsNoTracking()
            .ToDictionaryAsync(category => category.Id, cancellation_token);
        var spaces = await _db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);
        var lots = await _db_context.StockLots
            .AsNoTracking()
            .Where(lot => lot.Quantity > 0)
            .ToListAsync(cancellation_token);
        var loans = await _db_context.Loans
            .AsNoTracking()
            .Where(loan => loan.Status != LoanStatus.Returned)
            .ToListAsync(cancellation_token);
        var contacts = await _db_context.Contacts
            .AsNoTracking()
            .ToDictionaryAsync(contact => contact.Id, cancellation_token);
        var existing = await _db_context.Notifications
            .ToListAsync(cancellation_token);
        var settings = await _db_context.AlertSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellation_token);

        var expiry_alert_days = settings?.ExpiryAlertDays ?? AlertSettings.default_expiry_alert_days;
        var warranty_alert_days = settings?.WarrantyAlertDays ?? AlertSettings.default_warranty_alert_days;
        var loan_due_soon_days = settings?.LoanDueSoonDays ?? AlertSettings.default_loan_due_soon_days;

        var items_by_id = items.ToDictionary(item => item.Id);
        var desired = new Dictionary<string, DesiredAlert>(StringComparer.Ordinal);

        void Add(
            NotificationType type,
            string entity_type,
            Guid entity_id,
            string period,
            string title,
            string message)
        {
            var key = BuildDedupeKey(type, entity_type, entity_id, period);
            desired.TryAdd(key, new DesiredAlert(
                type,
                Notification.DefaultSeverityFor(type),
                title,
                message,
                entity_type,
                entity_id,
                key));
        }

        // Con 50.000 lotes (T-12.01) recorrer la lista por cada artículo y
        // rearmar la ruta de cada lote era cuadrático: se agrupan una vez y las
        // rutas se calculan una sola vez por espacio.
        var location_paths = new Dictionary<Guid, string>();
        string LocationOf(Guid space_id)
        {
            if (!location_paths.TryGetValue(space_id, out var path))
            {
                path = BuildLocationPath(spaces, space_id);
                location_paths[space_id] = path;
            }

            return path;
        }

        var lots_by_item = lots
            .GroupBy(lot => lot.ItemId)
            .ToDictionary(group => group.Key, group => group.ToList());

        foreach (var lot in lots)
        {
            if (!items_by_id.TryGetValue(lot.ItemId, out var item) || lot.ExpiryDate is not DateOnly expiry)
            {
                continue;
            }

            var alert_days = ResolveExpiryAlertDays(item, categories, expiry_alert_days);
            var location = LocationOf(lot.SpaceId);
            if (expiry < today)
            {
                Add(
                    NotificationType.Expired,
                    nameof(StockLot),
                    lot.Id,
                    expiry.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                    $"Producto vencido: {item.Name}",
                    $"Venció el {expiry:dd/MM/yyyy} · {location}");
            }
            else if (expiry <= today.AddDays(alert_days))
            {
                Add(
                    NotificationType.ExpiryApproaching,
                    nameof(StockLot),
                    lot.Id,
                    expiry.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                    $"Vence pronto: {item.Name}",
                    $"Vence el {expiry:dd/MM/yyyy} · {location}");
            }
        }

        var stock_by_item = lots_by_item.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.Sum(lot => lot.Quantity));

        foreach (var item in items)
        {
            if (item.WarrantyUntil is DateOnly warranty &&
                warranty >= today &&
                warranty <= today.AddDays(warranty_alert_days))
            {
                Add(
                    NotificationType.WarrantyExpiring,
                    nameof(Item),
                    item.Id,
                    warranty.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                    $"Garantía por vencer: {item.Name}",
                    $"La garantía vence el {warranty:dd/MM/yyyy}.");
            }

            if (item.MinimumStock <= 0)
            {
                continue;
            }

            var stock = stock_by_item.GetValueOrDefault(item.Id);
            var location = BuildItemLocationPath(
                lots_by_item.GetValueOrDefault(item.Id) ?? [],
                LocationOf);
            if (stock <= 0)
            {
                Add(
                    NotificationType.OutOfStock,
                    nameof(Item),
                    item.Id,
                    "current",
                    $"Sin stock: {item.Name}",
                    $"No quedan existencias (mínimo {FormatQuantity(item.MinimumStock, item.Unit)}) · {location}");
            }
            else if (stock <= item.MinimumStock)
            {
                Add(
                    NotificationType.LowStock,
                    nameof(Item),
                    item.Id,
                    "current",
                    $"Stock bajo: {item.Name}",
                    $"Quedan {FormatQuantity(stock, item.Unit)} " +
                    $"(mínimo {FormatQuantity(item.MinimumStock, item.Unit)}) · {location}");
            }
        }

        foreach (var loan in loans)
        {
            if (!items_by_id.TryGetValue(loan.ItemId, out var item))
            {
                continue;
            }

            var contact_name = contacts.TryGetValue(loan.ContactId, out var contact)
                ? contact.Name
                : "un contacto";
            var period = loan.ExpectedReturnDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

            if (loan.ExpectedReturnDate < today)
            {
                Add(
                    NotificationType.LoanOverdue,
                    nameof(Loan),
                    loan.Id,
                    period,
                    $"Préstamo vencido: {item.Name}",
                    $"Prestado a {contact_name} · debía devolverse el {loan.ExpectedReturnDate:dd/MM/yyyy}.");
            }
            else if (loan.ExpectedReturnDate <= today.AddDays(loan_due_soon_days))
            {
                Add(
                    NotificationType.LoanDueSoon,
                    nameof(Loan),
                    loan.Id,
                    period,
                    $"Devolución próxima: {item.Name}",
                    $"Prestado a {contact_name} · vence el {loan.ExpectedReturnDate:dd/MM/yyyy}.");
            }
        }

        var desired_keys = desired.Keys.ToHashSet(StringComparer.Ordinal);
        var existing_by_key = existing.ToDictionary(
            notification => notification.DedupeKey,
            StringComparer.Ordinal);
        var reopened_count = 0;
        var resolved_count = 0;

        foreach (var notification in existing)
        {
            if (notification.Type == NotificationType.ChangedByOther || notification.IsDismissed)
            {
                continue;
            }

            if (desired_keys.Contains(notification.DedupeKey))
            {
                if (notification.IsResolved && notification.Reopen(now).IsSuccess)
                {
                    reopened_count++;
                }

                continue;
            }

            if (!notification.IsResolved)
            {
                notification.Resolve(now);
                resolved_count++;
            }
        }

        var created_count = 0;
        foreach (var alert in desired.Values)
        {
            if (existing_by_key.ContainsKey(alert.DedupeKey))
            {
                continue;
            }

            var create_result = Notification.Create(
                _db_context.HouseholdId,
                alert.Type,
                alert.Severity,
                alert.Title,
                alert.Message,
                alert.EntityType,
                alert.EntityId,
                alert.DedupeKey);

            if (!create_result.IsSuccess)
            {
                return Result<AlertEvaluationResult>.Failure(
                    NotificationErrors.FromDomainError(create_result.Error!));
            }

            await _db_context.Notifications.AddAsync(create_result.Value!, cancellation_token);
            created_count++;
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<AlertEvaluationResult>.Success(
            new AlertEvaluationResult(created_count, reopened_count, resolved_count));
    }

    private static int ResolveExpiryAlertDays(
        Item item,
        IReadOnlyDictionary<Guid, Category> categories,
        int household_alert_days) =>
        item.ExpiryAlertDaysOverride ??
        (categories.TryGetValue(item.CategoryId, out var category)
            ? category.ExpiryAlertDays ?? household_alert_days
            : household_alert_days);

    private static string BuildItemLocationPath(
        IReadOnlyList<StockLot> item_lots,
        Func<Guid, string> location_of)
    {
        var paths = item_lots
            .Select(lot => location_of(lot.SpaceId))
            .Where(path => path.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return paths.Count == 0 ? "sin ubicación" : string.Join(" | ", paths);
    }

    private static string BuildLocationPath(
        IReadOnlyDictionary<Guid, Space> spaces,
        Guid space_id)
    {
        var parts = new List<string>();
        var visited_ids = new HashSet<Guid>();
        var current_id = space_id;

        while (visited_ids.Add(current_id) && spaces.TryGetValue(current_id, out var space))
        {
            parts.Add(space.Name);

            if (space.ParentId is not Guid parent_id)
            {
                break;
            }

            current_id = parent_id;
        }

        parts.Reverse();
        return string.Join(" › ", parts);
    }

    private static string FormatQuantity(decimal quantity, UnitOfMeasure unit) =>
        $"{quantity.ToString("0.##", CultureInfo.InvariantCulture)} {UnitLabel(unit)}";

    private static string UnitLabel(UnitOfMeasure unit) =>
        unit switch
        {
            UnitOfMeasure.Unit => "unidad",
            UnitOfMeasure.Kilogram => "kg",
            UnitOfMeasure.Gram => "g",
            UnitOfMeasure.Liter => "L",
            UnitOfMeasure.Milliliter => "ml",
            UnitOfMeasure.Package => "paquete",
            _ => unit.ToString()
        };

    private static string BuildDedupeKey(
        NotificationType type,
        string entity_type,
        Guid entity_id,
        string period) =>
        $"{type}:{entity_type}:{entity_id:N}:{period}";

    private sealed record DesiredAlert(
        NotificationType Type,
        NotificationSeverity Severity,
        string Title,
        string Message,
        string EntityType,
        Guid EntityId,
        string DedupeKey);
}
