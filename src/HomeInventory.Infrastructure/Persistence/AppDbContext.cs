using System.Text.Json;
using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Audit;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Common;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HomeInventory.Infrastructure.Persistence;

public class AppDbContext : DbContext, IAppDbContext
{
    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        Guid household_id,
        Guid? current_user_id = null) : base(options)
    {
        HouseholdId = household_id;
        CurrentUserId = current_user_id;
    }

    /// <summary>
    /// Para el contexto de PostgreSQL (<see cref="PostgresAppDbContext"/>), que
    /// comparte el modelo pero tiene sus propias migraciones.
    /// </summary>
    protected AppDbContext(
        DbContextOptions options,
        Guid household_id,
        Guid? current_user_id) : base(options)
    {
        HouseholdId = household_id;
        CurrentUserId = current_user_id;
    }

    /// <summary>
    /// Copia masiva al migrar entre local y nube: las filas se guardan tal cual,
    /// sin aplicar roles, autoría ni auditoría, porque no son cambios del usuario.
    /// </summary>
    public bool IsBulkImport { get; init; }

    public bool IsPostgres => Database.ProviderName == PostgresAppDbContext.provider_name;

    public Guid HouseholdId { get; }

    public Guid? CurrentUserId { get; }

    public DbSet<Household> Households => Set<Household>();

    public DbSet<Space> Spaces => Set<Space>();

    public DbSet<SpaceWall> SpaceWalls => Set<SpaceWall>();

    public DbSet<SpaceDoor> SpaceDoors => Set<SpaceDoor>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<CategoryField> CategoryFields => Set<CategoryField>();

    public DbSet<Item> Items => Set<Item>();

    public DbSet<StockLot> StockLots => Set<StockLot>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<Contact> Contacts => Set<Contact>();

    public DbSet<Loan> Loans => Set<Loan>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<AlertSettings> AlertSettings => Set<AlertSettings>();

    public DbSet<Attachment> Attachments => Set<Attachment>();

    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public override int SaveChanges() => SaveChanges(true);

    public override int SaveChanges(bool accept_all_changes_on_success)
    {
        if (IsBulkImport)
        {
            return base.SaveChanges(accept_all_changes_on_success);
        }

        EnforceRole(LoadCurrentRole());
        StampAuthorship();
        AppendAuditEntries();
        return base.SaveChanges(accept_all_changes_on_success);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellation_token = default) =>
        SaveChangesAsync(true, cancellation_token);

    public override async Task<int> SaveChangesAsync(
        bool accept_all_changes_on_success,
        CancellationToken cancellation_token = default)
    {
        if (IsBulkImport)
        {
            return await base.SaveChangesAsync(accept_all_changes_on_success, cancellation_token);
        }

        EnforceRole(await LoadCurrentRoleAsync(cancellation_token));
        StampAuthorship();
        AppendAuditEntries();
        return await base.SaveChangesAsync(accept_all_changes_on_success, cancellation_token);
    }

    // El rol se lee de la base en cada guardado: un cambio de rol rige desde
    // el próximo guardado y no depende de lo que informe quien abrió el contexto.
    private UserRole? LoadCurrentRole() =>
        CurrentUserId is { } user_id && HasPendingChanges()
            ? UserAccounts.AsNoTracking().Where(user => user.Id == user_id).Select(user => (UserRole?)user.Role).FirstOrDefault()
            : null;

    private async Task<UserRole?> LoadCurrentRoleAsync(CancellationToken cancellation_token) =>
        CurrentUserId is { } user_id && HasPendingChanges()
            ? await UserAccounts.AsNoTracking().Where(user => user.Id == user_id).Select(user => (UserRole?)user.Role).FirstOrDefaultAsync(cancellation_token)
            : null;

    private bool HasPendingChanges() =>
        ChangeTracker.Entries().Any(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

    private void EnforceRole(UserRole? role)
    {
        // Sin cuenta (procesos internos, pruebas o usuario local) no hay rol que aplicar.
        if (role is not { } current_role)
        {
            return;
        }

        var forbidden = ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .FirstOrDefault(entry => !RolePolicy.CanWrite(current_role, entry.Entity.GetType()));
        if (forbidden is not null)
        {
            throw new ForbiddenOperationException(RolePolicy.ReadOnlyForbidden.Message);
        }
    }

    private void StampAuthorship()
    {
        if (CurrentUserId is null)
        {
            return;
        }

        foreach (var entry in ChangeTracker.Entries<Entity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Property(nameof(Entity.CreatedByUserId)).CurrentValue = CurrentUserId;
                entry.Property(nameof(Entity.UpdatedByUserId)).CurrentValue = CurrentUserId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(nameof(Entity.UpdatedByUserId)).CurrentValue = CurrentUserId;
            }
        }
    }

    // Se agrega en el mismo guardado que los cambios: si el guardado falla,
    // tampoco queda el registro. Si se reintenta, se vuelve a calcular.
    private void AppendAuditEntries()
    {
        var audit_entries = AuditTrail.Collect(ChangeTracker, CurrentUserId, DateTimeOffset.UtcNow);
        if (audit_entries.Count > 0)
        {
            AuditEntries.AddRange(audit_entries);
        }
    }

    protected override void OnModelCreating(ModelBuilder model_builder)
    {
        ConfigureAuditEntry(model_builder.Entity<AuditEntry>());
        ConfigureHousehold(model_builder.Entity<Household>());
        ConfigureSpace(model_builder.Entity<Space>());
        ConfigureSpaceWall(model_builder.Entity<SpaceWall>());
        ConfigureSpaceDoor(model_builder.Entity<SpaceDoor>());
        ConfigureCategory(model_builder.Entity<Category>());
        ConfigureCategoryField(model_builder.Entity<CategoryField>());
        ConfigureItem(model_builder.Entity<Item>());
        ConfigureStockLot(model_builder.Entity<StockLot>());
        ConfigureStockMovement(model_builder.Entity<StockMovement>());
        ConfigureContact(model_builder.Entity<Contact>());
        ConfigureLoan(model_builder.Entity<Loan>());
        ConfigureNotification(model_builder.Entity<Notification>());
        ConfigureAlertSettings(model_builder.Entity<AlertSettings>());
        ConfigureAttachment(model_builder.Entity<Attachment>());
        ConfigureUserAccount(model_builder.Entity<UserAccount>());
        ConfigureUserPreference(model_builder.Entity<UserPreference>());
    }

    private void ConfigureHousehold(EntityTypeBuilder<Household> builder)
    {
        ConfigureEntity(builder, "households");
        builder.Property(household => household.Name).HasMaxLength(200).IsRequired();
        builder.Property(household => household.MaxAccounts).IsRequired();
        builder.HasIndex(household => household.HouseholdId).IsUnique();
        builder.HasQueryFilter(household => household.Id == HouseholdId && household.DeletedAtUtc == null);
    }

    private void ConfigureSpace(EntityTypeBuilder<Space> builder)
    {
        ConfigureEntity(builder, "spaces");
        builder.Property(space => space.Type).HasConversion<string>().HasMaxLength(32);
        builder.Property(space => space.Name).HasMaxLength(200).IsRequired();
        builder.Property(space => space.Description).HasMaxLength(2000).IsRequired();
        builder.Property(space => space.Color).HasMaxLength(16).IsRequired();
        builder.Property(space => space.ShapeKind)
            .HasConversion(new ValueConverter<SpaceShapeKind, string>(
                kind => kind.ToString(),
                stored => ParseShapeKind(stored)))
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(space => space.ShapePoints).HasMaxLength(4000).IsRequired();
        ConfigureDecimal(builder.Property(space => space.PositionX));
        ConfigureDecimal(builder.Property(space => space.PositionY));
        ConfigureDecimal(builder.Property(space => space.PositionZ));
        ConfigureDecimal(builder.Property(space => space.Width));
        ConfigureDecimal(builder.Property(space => space.Height));
        ConfigureDecimal(builder.Property(space => space.Depth));
        ConfigureDecimal(builder.Property(space => space.RotationYDegrees));
        builder.HasIndex(space => new { space.HouseholdId, space.ParentId });
        builder.HasQueryFilter(space => space.HouseholdId == HouseholdId && space.DeletedAtUtc == null);

        builder.HasMany<SpaceWall>()
            .WithOne()
            .HasForeignKey(wall => wall.SpaceId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private void ConfigureSpaceWall(EntityTypeBuilder<SpaceWall> builder)
    {
        ConfigureEntity(builder, "space_walls");
        ConfigureDecimal(builder.Property(wall => wall.StartX));
        ConfigureDecimal(builder.Property(wall => wall.StartZ));
        ConfigureDecimal(builder.Property(wall => wall.EndX));
        ConfigureDecimal(builder.Property(wall => wall.EndZ));
        ConfigureDecimal(builder.Property(wall => wall.Thickness));
        ConfigureDecimal(builder.Property(wall => wall.Height));
        builder.HasIndex(wall => new { wall.HouseholdId, wall.SpaceId });
        builder.HasQueryFilter(wall => wall.HouseholdId == HouseholdId && wall.DeletedAtUtc == null);

        builder.HasMany<SpaceDoor>()
            .WithOne()
            .HasForeignKey(door => door.WallId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private void ConfigureSpaceDoor(EntityTypeBuilder<SpaceDoor> builder)
    {
        ConfigureEntity(builder, "space_doors");
        ConfigureDecimal(builder.Property(door => door.OffsetCentimeters));
        ConfigureDecimal(builder.Property(door => door.Width));
        ConfigureDecimal(builder.Property(door => door.Height));
        builder.Property(door => door.IsOpening).IsRequired();
        builder.HasIndex(door => new { door.HouseholdId, door.WallId });
        builder.HasQueryFilter(door => door.HouseholdId == HouseholdId && door.DeletedAtUtc == null);
    }

    private void ConfigureCategory(EntityTypeBuilder<Category> builder)
    {
        ConfigureEntity(builder, "categories");
        builder.Property(category => category.Name).HasMaxLength(200).IsRequired();
        builder.Property(category => category.Icon).HasMaxLength(100).IsRequired();
        builder.Property(category => category.Color).HasMaxLength(16).IsRequired();
        builder.HasIndex(category => new { category.HouseholdId, category.Name }).IsUnique();
        builder.HasMany<CategoryField>().WithOne().HasForeignKey(field => field.CategoryId);
        builder.HasQueryFilter(category => category.HouseholdId == HouseholdId && category.DeletedAtUtc == null);
    }

    private void ConfigureCategoryField(EntityTypeBuilder<CategoryField> builder)
    {
        ConfigureEntity(builder, "category_fields");
        builder.Property(field => field.Key).HasMaxLength(100).IsRequired();
        builder.Property(field => field.Label).HasMaxLength(200).IsRequired();
        builder.Property(field => field.DataType).HasConversion<string>().HasMaxLength(32);
        builder.Property(field => field.Options)
            .HasConversion(
                options => JsonSerializer.Serialize(options, (JsonSerializerOptions?)null),
                options => JsonSerializer.Deserialize<string[]>(options, (JsonSerializerOptions?)null) ?? Array.Empty<string>());
        builder.HasIndex(field => new { field.CategoryId, field.Key }).IsUnique();
        builder.HasQueryFilter(field => field.HouseholdId == HouseholdId && field.DeletedAtUtc == null);
    }

    private void ConfigureItem(EntityTypeBuilder<Item> builder)
    {
        ConfigureEntity(builder, "items");
        builder.Property(item => item.Name).HasMaxLength(300).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(4000).IsRequired();
        builder.Property(item => item.Barcode).HasMaxLength(100);
        builder.Property(item => item.Brand).HasMaxLength(200);
        builder.Property(item => item.Unit).HasConversion<string>().HasMaxLength(32);
        ConfigureDecimal(builder.Property(item => item.MinimumStock));
        ConfigureDecimal(builder.Property(item => item.PurchasePrice));
        builder.Property(item => item.Tags)
            .HasConversion(
                tags => JsonSerializer.Serialize(tags, (JsonSerializerOptions?)null),
                tags => JsonSerializer.Deserialize<string[]>(tags, (JsonSerializerOptions?)null) ?? Array.Empty<string>());
        builder.Property(item => item.ExtraData)
            .HasConversion(
                data => JsonSerializer.Serialize(data, (JsonSerializerOptions?)null),
                data => JsonSerializer.Deserialize<Dictionary<string, string>>(data, (JsonSerializerOptions?)null) ?? new());
        builder.HasIndex(item => new { item.HouseholdId, item.CategoryId });
        builder.HasIndex(item => item.Barcode);
        builder.HasQueryFilter(item => item.HouseholdId == HouseholdId && item.DeletedAtUtc == null);
    }

    private void ConfigureStockLot(EntityTypeBuilder<StockLot> builder)
    {
        ConfigureEntity(builder, "stock_lots");
        ConfigureDecimal(builder.Property(lot => lot.Quantity));
        builder.Property(lot => lot.Notes).HasMaxLength(2000);
        builder.HasIndex(lot => lot.SpaceId);
        builder.HasIndex(lot => lot.ItemId);
        builder.HasIndex(lot => lot.ExpiryDate);
        builder.HasQueryFilter(lot => lot.HouseholdId == HouseholdId && lot.DeletedAtUtc == null);
    }

    private void ConfigureStockMovement(EntityTypeBuilder<StockMovement> builder)
    {
        ConfigureEntity(builder, "stock_movements");
        builder.Property(movement => movement.Type).HasConversion<string>().HasMaxLength(32);
        ConfigureDecimal(builder.Property(movement => movement.Quantity));
        builder.Property(movement => movement.Reason).HasMaxLength(2000);
        builder.Property(movement => movement.DeviceId).HasMaxLength(200);
        builder.HasIndex(movement => new { movement.ItemId, movement.OccurredAtUtc });
        builder.HasQueryFilter(movement => movement.HouseholdId == HouseholdId && movement.DeletedAtUtc == null);
    }

    private void ConfigureAttachment(EntityTypeBuilder<Attachment> builder)
    {
        ConfigureEntity(builder, "attachments");
        builder.Property(attachment => attachment.OwnerType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(attachment => attachment.OwnerId).IsRequired();
        builder.Property(attachment => attachment.StoragePath).HasMaxLength(500).IsRequired();
        builder.Property(attachment => attachment.ThumbnailPath).HasMaxLength(500).IsRequired();
        builder.Property(attachment => attachment.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(attachment => attachment.SizeBytes).IsRequired();
        builder.Property(attachment => attachment.IsPrimary).IsRequired();
        builder.HasIndex(attachment => new { attachment.HouseholdId, attachment.OwnerType, attachment.OwnerId });
        builder.HasIndex(attachment => new { attachment.HouseholdId, attachment.OwnerId, attachment.IsPrimary });
        builder.HasQueryFilter(attachment => attachment.HouseholdId == HouseholdId && attachment.DeletedAtUtc == null);
    }

    private void ConfigureUserAccount(EntityTypeBuilder<UserAccount> builder)
    {
        ConfigureEntity(builder, "user_accounts");
        builder.Property(user => user.Username).HasMaxLength(100).IsRequired();
        builder.Property(user => user.NormalizedUsername).HasMaxLength(100).IsRequired();
        builder.Property(user => user.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(user => user.PasswordHash).HasMaxLength(500).IsRequired();
        builder.Property(user => user.FailedLoginAttempts).IsRequired();
        builder.Property(user => user.Role).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.HasIndex(user => new { user.HouseholdId, user.NormalizedUsername }).IsUnique();
        builder.HasQueryFilter(user => user.HouseholdId == HouseholdId && user.DeletedAtUtc == null);
    }

    private void ConfigureUserPreference(EntityTypeBuilder<UserPreference> builder)
    {
        ConfigureEntity(builder, "user_preferences");
        builder.Property(preference => preference.UserId).IsRequired();
        builder.Property(preference => preference.Theme).HasConversion<string>().HasMaxLength(16);
        builder.Property(preference => preference.Language).HasMaxLength(10).IsRequired();
        builder.Property(preference => preference.DefaultUnit).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(preference => preference.UserId).IsUnique();
        builder.HasQueryFilter(preference =>
            preference.HouseholdId == HouseholdId && preference.DeletedAtUtc == null);
    }

    private void ConfigureContact(EntityTypeBuilder<Contact> builder)
    {
        ConfigureEntity(builder, "contacts");
        builder.Property(contact => contact.Name).HasMaxLength(200).IsRequired();
        builder.Property(contact => contact.Phone).HasMaxLength(50);
        builder.Property(contact => contact.Notes).HasMaxLength(2000);
        builder.HasIndex(contact => new { contact.HouseholdId, contact.Name });
        builder.HasQueryFilter(contact => contact.HouseholdId == HouseholdId && contact.DeletedAtUtc == null);
    }

    private void ConfigureLoan(EntityTypeBuilder<Loan> builder)
    {
        ConfigureEntity(builder, "loans");
        ConfigureDecimal(builder.Property(loan => loan.Quantity));
        builder.Property(loan => loan.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(loan => loan.Notes).HasMaxLength(2000);
        builder.HasIndex(loan => new { loan.Status, loan.ExpectedReturnDate });
        builder.HasIndex(loan => loan.ItemId);
        builder.HasIndex(loan => loan.ContactId);
        builder.HasQueryFilter(loan => loan.HouseholdId == HouseholdId && loan.DeletedAtUtc == null);
    }

    private void ConfigureNotification(EntityTypeBuilder<Notification> builder)
    {
        ConfigureEntity(builder, "notifications");
        builder.Property(notification => notification.Type)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(notification => notification.Severity)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(notification => notification.Title).HasMaxLength(200).IsRequired();
        builder.Property(notification => notification.Message).HasMaxLength(1000).IsRequired();
        builder.Property(notification => notification.EntityType).HasMaxLength(100).IsRequired();
        builder.Property(notification => notification.DedupeKey).HasMaxLength(300).IsRequired();
        builder.HasIndex(notification => new { notification.UserId, notification.ReadAtUtc });
        builder.HasIndex(notification => notification.DedupeKey).IsUnique();
        builder.HasQueryFilter(notification =>
            notification.HouseholdId == HouseholdId && notification.DeletedAtUtc == null);
    }

    private void ConfigureAlertSettings(EntityTypeBuilder<AlertSettings> builder)
    {
        ConfigureEntity(builder, "alert_settings");
        builder.Property(settings => settings.ExpiryAlertDays).IsRequired();
        builder.Property(settings => settings.WarrantyAlertDays).IsRequired();
        builder.Property(settings => settings.LoanDueSoonDays).IsRequired();
        builder.HasQueryFilter(settings =>
            settings.HouseholdId == HouseholdId && settings.DeletedAtUtc == null);
    }

    private void ConfigureAuditEntry(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.HouseholdId).IsRequired();
        // Se guarda en ticks UTC para poder filtrar y ordenar por fecha en SQLite.
        builder.Property(entry => entry.OccurredAtUtc)
            .HasConversion(new ValueConverter<DateTimeOffset, long>(
                value => value.UtcTicks,
                ticks => new DateTimeOffset(ticks, TimeSpan.Zero)))
            .IsRequired();
        builder.Property(entry => entry.EntityType).HasMaxLength(AuditEntry.max_entity_type_length).IsRequired();
        builder.Property(entry => entry.EntityName).HasMaxLength(AuditEntry.max_entity_name_length).IsRequired();
        builder.Property(entry => entry.Action).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(entry => entry.Changes).IsRequired();
        builder.HasIndex(entry => new { entry.HouseholdId, entry.OccurredAtUtc });
        builder.HasIndex(entry => new { entry.EntityType, entry.EntityId });
        builder.HasQueryFilter(entry => entry.HouseholdId == HouseholdId);
    }

    private static void ConfigureEntity<TEntity>(EntityTypeBuilder<TEntity> builder, string table_name)
        where TEntity : Entity
    {
        builder.ToTable(table_name);
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.HouseholdId).IsRequired();
        builder.Property(entity => entity.Version).IsConcurrencyToken();
        builder.Property(entity => entity.CreatedAtUtc).IsRequired();
        builder.Property(entity => entity.UpdatedAtUtc).IsRequired();
    }

    /// <summary>
    /// Las filas creadas antes de existir la figura tienen el texto vacío; se
    /// interpretan como rectángulo para no fallar al abrir datos antiguos.
    /// </summary>
    private static SpaceShapeKind ParseShapeKind(string? stored) =>
        Enum.TryParse<SpaceShapeKind>(stored, ignoreCase: true, out var kind) && Enum.IsDefined(kind)
            ? kind
            : SpaceShapeKind.Rectangle;

    private static void ConfigureDecimal(PropertyBuilder<decimal> property)
    {
        property.HasConversion<string>();
    }

    private static void ConfigureDecimal(PropertyBuilder<decimal?> property)
    {
        property.HasConversion<string>();
    }
}
