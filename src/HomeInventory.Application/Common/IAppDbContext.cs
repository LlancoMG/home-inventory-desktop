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
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Common;

public interface IAppDbContext
{
    Guid HouseholdId { get; }

    DbSet<Household> Households { get; }

    DbSet<Space> Spaces { get; }

    DbSet<SpaceWall> SpaceWalls { get; }

    DbSet<SpaceDoor> SpaceDoors { get; }

    DbSet<Category> Categories { get; }

    DbSet<CategoryField> CategoryFields { get; }

    DbSet<Item> Items { get; }

    DbSet<StockLot> StockLots { get; }

    DbSet<StockMovement> StockMovements { get; }

    DbSet<Contact> Contacts { get; }

    DbSet<Loan> Loans { get; }

    DbSet<Notification> Notifications { get; }

    DbSet<AlertSettings> AlertSettings { get; }

    DbSet<Attachment> Attachments { get; }

    DbSet<UserAccount> UserAccounts { get; }

    DbSet<UserPreference> UserPreferences { get; }

    /// <summary>Registros de auditoría; los escribe el propio guardado, los casos de uso solo los leen.</summary>
    DbSet<AuditEntry> AuditEntries { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellation_token = default);
}
