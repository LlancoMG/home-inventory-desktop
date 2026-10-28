using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Common;

public interface IAppDbContext
{
    Guid HouseholdId { get; }

    DbSet<Space> Spaces { get; }

    DbSet<Category> Categories { get; }

    DbSet<CategoryField> CategoryFields { get; }

    DbSet<Item> Items { get; }

    DbSet<StockLot> StockLots { get; }

    DbSet<StockMovement> StockMovements { get; }

    DbSet<Attachment> Attachments { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellation_token = default);
}
