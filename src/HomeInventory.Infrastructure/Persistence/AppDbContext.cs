using System.Text.Json;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Common;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeInventory.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext, IAppDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options, Guid household_id) : base(options)
    {
        HouseholdId = household_id;
    }

    public Guid HouseholdId { get; }

    public DbSet<Space> Spaces => Set<Space>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<CategoryField> CategoryFields => Set<CategoryField>();

    public DbSet<Item> Items => Set<Item>();

    public DbSet<StockLot> StockLots => Set<StockLot>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<Attachment> Attachments => Set<Attachment>();

    protected override void OnModelCreating(ModelBuilder model_builder)
    {
        ConfigureSpace(model_builder.Entity<Space>());
        ConfigureCategory(model_builder.Entity<Category>());
        ConfigureCategoryField(model_builder.Entity<CategoryField>());
        ConfigureItem(model_builder.Entity<Item>());
        ConfigureStockLot(model_builder.Entity<StockLot>());
        ConfigureStockMovement(model_builder.Entity<StockMovement>());
        ConfigureAttachment(model_builder.Entity<Attachment>());
    }

    private void ConfigureSpace(EntityTypeBuilder<Space> builder)
    {
        ConfigureEntity(builder, "spaces");
        builder.Property(space => space.Type).HasConversion<string>().HasMaxLength(32);
        builder.Property(space => space.Name).HasMaxLength(200).IsRequired();
        builder.Property(space => space.Description).HasMaxLength(2000).IsRequired();
        builder.Property(space => space.Color).HasMaxLength(16).IsRequired();
        ConfigureDecimal(builder.Property(space => space.PositionX));
        ConfigureDecimal(builder.Property(space => space.PositionY));
        ConfigureDecimal(builder.Property(space => space.PositionZ));
        ConfigureDecimal(builder.Property(space => space.Width));
        ConfigureDecimal(builder.Property(space => space.Height));
        ConfigureDecimal(builder.Property(space => space.Depth));
        ConfigureDecimal(builder.Property(space => space.RotationYDegrees));
        builder.HasIndex(space => new { space.HouseholdId, space.ParentId });
        builder.HasQueryFilter(space => space.HouseholdId == HouseholdId && space.DeletedAtUtc == null);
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

    private static void ConfigureDecimal(PropertyBuilder<decimal> property)
    {
        property.HasConversion<string>();
    }

    private static void ConfigureDecimal(PropertyBuilder<decimal?> property)
    {
        property.HasConversion<string>();
    }
}
