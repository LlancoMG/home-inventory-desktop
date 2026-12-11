using HomeInventory.Application.Common;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Audit;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using HomeInventory.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Infrastructure.Cloud;

/// <summary>
/// Extremo de una migración: cómo abrir un contexto de importación (sin roles,
/// autoría ni auditoría) para un hogar y dónde están sus fotos.
/// </summary>
public sealed record MigrationEndpoint(
    Func<Guid, AppDbContext> CreateImportContext,
    IPhotoStorageService Photos,
    IPhotoArchive PhotoArchive);

public sealed record InventoryMigrationSummary(
    int Households,
    int Rows,
    int Photos,
    int MissingPhotos,
    int IndexedItems);

/// <summary>
/// Copia todo el inventario entre la base local y la nube (en cualquier
/// sentido, T-15.03). Se conservan identificadores, versiones, fechas y filas
/// borradas lógicamente. El origen no se modifica nunca; si la copia falla,
/// el destino se vacía para no dejar datos a medias.
/// </summary>
public sealed class InventoryDataMigrator
{
    public const int batch_size = 500;

    // Orden de inserción: primero lo que otras tablas referencian.
    private static readonly string[] table_names =
    [
        "households", "user_accounts", "user_preferences", "categories", "category_fields",
        "spaces", "space_walls", "space_doors", "items", "stock_lots", "stock_movements",
        "contacts", "loans", "notifications", "alert_settings", "attachments", "audit_entries"
    ];

    public async Task<bool> HasDataAsync(MigrationEndpoint endpoint, CancellationToken cancellation_token = default)
    {
        await using var db_context = endpoint.CreateImportContext(Guid.Empty);
        return await db_context.Households.IgnoreQueryFilters().AnyAsync(cancellation_token);
    }

    public async Task<Result<InventoryMigrationSummary>> MigrateAsync(
        MigrationEndpoint source,
        MigrationEndpoint target,
        IProgress<string>? progress = null,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        if (await HasDataAsync(target, cancellation_token))
        {
            return Result<InventoryMigrationSummary>.Failure(CloudErrors.TargetNotEmpty);
        }

        try
        {
            var rows = 0;
            progress?.Report("Copiando hogares y cuentas…");
            rows += await CopyAsync<Household>(source, target, cancellation_token);
            rows += await CopyAsync<UserAccount>(source, target, cancellation_token);
            rows += await CopyAsync<UserPreference>(source, target, cancellation_token);
            progress?.Report("Copiando categorías y espacios…");
            rows += await CopyAsync<Category>(source, target, cancellation_token);
            rows += await CopyAsync<CategoryField>(source, target, cancellation_token);
            rows += await CopyAsync<Space>(source, target, cancellation_token);
            rows += await CopyAsync<SpaceWall>(source, target, cancellation_token);
            rows += await CopyAsync<SpaceDoor>(source, target, cancellation_token);
            progress?.Report("Copiando artículos, lotes y movimientos…");
            rows += await CopyAsync<Item>(source, target, cancellation_token);
            rows += await CopyAsync<StockLot>(source, target, cancellation_token);
            rows += await CopyAsync<StockMovement>(source, target, cancellation_token);
            progress?.Report("Copiando préstamos y avisos…");
            rows += await CopyAsync<Contact>(source, target, cancellation_token);
            rows += await CopyAsync<Loan>(source, target, cancellation_token);
            rows += await CopyAsync<Notification>(source, target, cancellation_token);
            rows += await CopyAsync<AlertSettings>(source, target, cancellation_token);
            rows += await CopyAsync<AuditEntry>(source, target, cancellation_token);
            progress?.Report("Copiando fotos…");
            var (photos, missing_photos) = await CopyAttachmentsAsync(source, target, cancellation_token);
            rows += photos + missing_photos;
            progress?.Report("Reconstruyendo el índice de búsqueda…");
            var (households, indexed) = await RebuildSearchIndexAsync(target, cancellation_token);

            return Result<InventoryMigrationSummary>.Success(
                new InventoryMigrationSummary(households, rows, photos, missing_photos, indexed));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await ClearAsync(target, CancellationToken.None);
            return Result<InventoryMigrationSummary>.Failure(CloudErrors.MigrationFailed with
            {
                Message = $"{CloudErrors.MigrationFailed.Message} Detalle: {exception.GetBaseException().Message}"
            });
        }
        catch (OperationCanceledException)
        {
            await ClearAsync(target, CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Vacía todas las tablas del inventario en el destino. Solo se usa con
    /// confirmación explícita del usuario o para deshacer una copia fallida.
    /// </summary>
    public async Task ClearAsync(MigrationEndpoint endpoint, CancellationToken cancellation_token = default)
    {
        await using var db_context = endpoint.CreateImportContext(Guid.Empty);
        var extra_tables = db_context.IsPostgres ? new[] { "items_search", "photo_blobs" } : ["items_search"];
        foreach (var table in extra_tables.Concat(table_names.Reverse()))
        {
            // Los nombres salen de la lista fija de arriba, nunca del usuario.
#pragma warning disable EF1002
            await db_context.Database.ExecuteSqlRawAsync($"DELETE FROM {table};", cancellation_token);
#pragma warning restore EF1002
        }
    }

    private static async Task<int> CopyAsync<TEntity>(
        MigrationEndpoint source,
        MigrationEndpoint target,
        CancellationToken cancellation_token)
        where TEntity : class
    {
        await using var source_context = source.CreateImportContext(Guid.Empty);
        var rows = await source_context.Set<TEntity>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        foreach (var batch in rows.Chunk(batch_size))
        {
            await using var target_context = target.CreateImportContext(Guid.Empty);
            target_context.Set<TEntity>().AddRange(batch);
            await target_context.SaveChangesAsync(cancellation_token);
        }

        return rows.Count;
    }

    private static async Task<(int Copied, int Missing)> CopyAttachmentsAsync(
        MigrationEndpoint source,
        MigrationEndpoint target,
        CancellationToken cancellation_token)
    {
        await using var source_context = source.CreateImportContext(Guid.Empty);
        var attachments = await source_context.Attachments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        var copied = 0;
        var missing = 0;
        foreach (var batch in attachments.Chunk(50))
        {
            await using var target_context = target.CreateImportContext(Guid.Empty);
            foreach (var attachment in batch)
            {
                var entry = target_context.Attachments.Add(attachment);
                var full = await source.Photos.ReadPhotoAsync(attachment.StoragePath, cancellation_token);
                if (full is null)
                {
                    // El archivo ya no estaba en el origen: se conserva el registro
                    // tal cual, igual que antes de migrar.
                    missing++;
                    continue;
                }

                var thumbnail = await source.Photos.ReadThumbnailAsync(attachment.ThumbnailPath, cancellation_token) ?? full;
                var stored = await target.PhotoArchive.ImportAsync(full, thumbnail, attachment.ContentType, cancellation_token);
                entry.Property(nameof(Attachment.StoragePath)).CurrentValue = stored.StoragePath;
                entry.Property(nameof(Attachment.ThumbnailPath)).CurrentValue = stored.ThumbnailPath;
                copied++;
            }

            await target_context.SaveChangesAsync(cancellation_token);
        }

        return (copied, missing);
    }

    private static async Task<(int Households, int Indexed)> RebuildSearchIndexAsync(
        MigrationEndpoint target,
        CancellationToken cancellation_token)
    {
        List<Guid> household_ids;
        await using (var db_context = target.CreateImportContext(Guid.Empty))
        {
            household_ids = await db_context.Households
                .IgnoreQueryFilters()
                .Select(household => household.Id)
                .ToListAsync(cancellation_token);
        }

        var indexed = 0;
        foreach (var household_id in household_ids)
        {
            await using var db_context = target.CreateImportContext(household_id);
            var indexer = new ItemSearchIndexer(db_context);
            var item_ids = await db_context.Items.Select(item => item.Id).ToListAsync(cancellation_token);
            foreach (var item_id in item_ids)
            {
                await indexer.IndexItemAsync(item_id, cancellation_token);
                indexed++;
            }
        }

        return (household_ids.Count, indexed);
    }
}
