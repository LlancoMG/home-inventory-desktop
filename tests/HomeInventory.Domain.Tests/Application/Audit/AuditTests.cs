using HomeInventory.Application.Audit;
using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Audit;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Audit;

public sealed class AuditTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    public AuditTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;

        using var db_context = CreateContext();
        db_context.Database.EnsureCreated();
        db_context.Households.Add(Household.Create(_household_id, "Mi hogar").Value!);
        db_context.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Save_RecordsCreationUpdateAndSoftDeleteWithAuthor()
    {
        var admin_id = await AddUserAsync("ana", UserRole.Administrator);
        Guid category_id;
        await using (var db_context = CreateContext(admin_id))
        {
            var category = Category.Create(_household_id, "Despensa", "box", "#336699", false, null).Value!;
            category_id = category.Id;
            db_context.Categories.Add(category);
            await db_context.SaveChangesAsync();

            category.Update("Alacena", "box", "#336699", 5, _now);
            await db_context.SaveChangesAsync();

            category.Delete(_now);
            await db_context.SaveChangesAsync();

            // Guardar sin cambios no deja registro.
            await db_context.SaveChangesAsync();
        }

        var entries = await ReadEntriesAsync(category_id);
        Assert.Equal([AuditAction.Created, AuditAction.Updated, AuditAction.Deleted], entries.Select(entry => entry.Action));
        Assert.All(entries, entry => Assert.Equal(admin_id, entry.UserId));
        Assert.All(entries, entry => Assert.Equal(nameof(Category), entry.EntityType));

        var created_changes = AuditChanges.Deserialize(entries[0].Changes);
        Assert.Contains(created_changes, change => change.Field == "Name" && change.OldValue is null && change.NewValue == "Despensa");
        Assert.DoesNotContain(created_changes, change => change.Field is "Version" or "UpdatedAtUtc" or "Id");

        var updated_changes = AuditChanges.Deserialize(entries[1].Changes);
        Assert.Contains(updated_changes, change => change.Field == "Name" && change.OldValue == "Despensa" && change.NewValue == "Alacena");
        Assert.Contains(updated_changes, change => change.Field == "ExpiryAlertDays" && change.OldValue is null && change.NewValue == "5");
        Assert.Equal("Alacena", entries[1].EntityName);
        Assert.Empty(AuditChanges.Deserialize(entries[2].Changes));
    }

    [Fact]
    public async Task Save_HidesPasswordsAndIgnoresLoginsAndNotifications()
    {
        var user_id = await AddUserAsync("ana", UserRole.Administrator, "hash-secreto-1");
        await using (var db_context = CreateContext(user_id))
        {
            var user = await db_context.UserAccounts.SingleAsync(candidate => candidate.Id == user_id);
            user.RecordSuccessfulLogin(_now);
            await db_context.SaveChangesAsync();

            user.ChangePassword("hash-secreto-2", _now);
            db_context.Notifications.Add(Notification.Create(
                _household_id,
                NotificationType.LowStock,
                NotificationSeverity.Warning,
                "Aviso",
                "Mensaje",
                "Item",
                Guid.NewGuid(),
                "LowStock:prueba").Value!);
            await db_context.SaveChangesAsync();
        }

        var entries = await ReadEntriesAsync(user_id);
        Assert.Equal([AuditAction.Created, AuditAction.Updated], entries.Select(entry => entry.Action));
        Assert.All(entries, entry => Assert.DoesNotContain("hash-secreto", entry.Changes, StringComparison.Ordinal));
        Assert.Contains(
            AuditChanges.Deserialize(entries[1].Changes),
            change => change.Field == "PasswordHash" && change.OldValue is null && change.NewValue == "(cambiada)");

        await using var check_context = CreateContext();
        Assert.False(await check_context.AuditEntries.AnyAsync(entry => entry.EntityType == nameof(Notification)));
    }

    [Fact]
    public async Task Save_RecordsHardDeleteAndDiscardsEntriesOfRejectedSaves()
    {
        var reader_id = await AddUserAsync("beto", UserRole.ReadOnly);
        var category = Category.Create(_household_id, "Garaje", "box", "#336699", false, null).Value!;
        await using (var db_context = CreateContext())
        {
            db_context.Categories.Add(category);
            await db_context.SaveChangesAsync();
            db_context.Categories.Remove(category);
            await db_context.SaveChangesAsync();
        }

        await using (var reader_context = CreateContext(reader_id))
        {
            reader_context.Categories.Add(Category.Create(_household_id, "Prohibida", "box", "#336699", false, null).Value!);
            await Assert.ThrowsAsync<ForbiddenOperationException>(() => reader_context.SaveChangesAsync());
        }

        var entries = await ReadEntriesAsync(category.Id);
        Assert.Equal([AuditAction.Created, AuditAction.Deleted], entries.Select(entry => entry.Action));
        Assert.Equal("Garaje", entries[1].EntityName);
        Assert.Null(entries[0].UserId);

        await using var check_context = CreateContext();
        Assert.False(await check_context.AuditEntries.AnyAsync(entry => entry.EntityName == "Prohibida"));
    }

    [Fact]
    public async Task ListAuditEntries_RequiresAdministrator()
    {
        await using var db_context = CreateContext();
        var handler = new ListAuditEntriesHandler(db_context, new CurrentUser(Guid.NewGuid(), _household_id, UserRole.Editor));

        var result = await handler.HandleAsync(new ListAuditEntriesQuery());

        Assert.False(result.IsSuccess);
        Assert.Equal(RolePolicy.AdministratorRequired, result.Error);
    }

    [Fact]
    public async Task ListAuditEntries_FiltersAndDescribesEntries()
    {
        var admin_id = await AddUserAsync("ana", UserRole.Administrator);
        await using (var db_context = CreateContext(admin_id))
        {
            db_context.Categories.Add(Category.Create(_household_id, "Despensa", "box", "#336699", false, null).Value!);
            await db_context.SaveChangesAsync();
        }

        await using (var system_context = CreateContext())
        {
            system_context.Categories.Add(Category.Create(_household_id, "Taller", "box", "#336699", false, null).Value!);
            await system_context.SaveChangesAsync();
        }

        await using var query_context = CreateContext();
        var handler = new ListAuditEntriesHandler(query_context, new CurrentUser(admin_id, _household_id, UserRole.Administrator));

        var all = (await handler.HandleAsync(new ListAuditEntriesQuery())).Value!;
        Assert.Equal(4, all.Count); // hogar, cuenta y dos categorías
        Assert.Equal("Taller", all[0].EntityName);
        Assert.Equal(AuditNames.system_user, all[0].UserName);
        Assert.Equal("Categoría", all[0].EntityTypeName);
        Assert.Equal("Creación", all[0].ActionName);
        Assert.Contains("Nombre: Taller", all[0].Summary, StringComparison.Ordinal);

        var by_type = (await handler.HandleAsync(new ListAuditEntriesQuery(EntityType: nameof(Category)))).Value!;
        Assert.Equal(2, by_type.Count);

        var by_user = (await handler.HandleAsync(new ListAuditEntriesQuery(UserId: admin_id))).Value!;
        Assert.Equal(["Despensa"], by_user.Select(entry => entry.EntityName));
        Assert.Equal("ana", by_user[0].UserName);

        var by_text = (await handler.HandleAsync(new ListAuditEntriesQuery(Text: "Taller"))).Value!;
        Assert.Single(by_text);

        var future = (await handler.HandleAsync(new ListAuditEntriesQuery(FromUtc: DateTimeOffset.UtcNow.AddDays(1)))).Value!;
        Assert.Empty(future);

        var until_now = (await handler.HandleAsync(new ListAuditEntriesQuery(ToUtc: DateTimeOffset.UtcNow.AddMinutes(1), Limit: 1))).Value!;
        Assert.Single(until_now);
    }

    [Fact]
    public void AuditEntry_CreateValidatesAndTruncates()
    {
        var long_name = new string('x', AuditEntry.max_entity_name_length + 10);
        var entry = AuditEntry.Create(_household_id, _now, null, " Item ", Guid.NewGuid(), long_name, AuditAction.Updated, "[]");

        Assert.Equal("Item", entry.EntityType);
        Assert.Equal(AuditEntry.max_entity_name_length, entry.EntityName.Length);
        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(string.Empty, AuditEntry.Create(_household_id, _now, null, "Item", Guid.NewGuid(), null, AuditAction.Created, "[]").EntityName);
        Assert.Throws<ArgumentException>(() => AuditEntry.Create(_household_id, _now, null, " ", Guid.NewGuid(), null, AuditAction.Created, "[]"));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditEntry.Create(_household_id, _now, null, "Item", Guid.NewGuid(), null, (AuditAction)9, "[]"));
    }

    [Fact]
    public void AuditChanges_RoundTripsAndToleratesBadText()
    {
        var json = AuditChanges.Serialize([new AuditFieldChange("Name", "a", "b"), new AuditFieldChange("Brand", null, "c")]);

        var changes = AuditChanges.Deserialize(json);

        Assert.Equal(2, changes.Count);
        Assert.Equal(new AuditFieldChange("Name", "a", "b"), changes[0]);
        Assert.DoesNotContain("\"old\":null", json, StringComparison.Ordinal);
        Assert.Contains("Cañería", AuditChanges.Serialize([new AuditFieldChange("Name", null, "Cañería")]), StringComparison.Ordinal);
        Assert.Empty(AuditChanges.Deserialize(null));
        Assert.Empty(AuditChanges.Deserialize("no es json"));
        Assert.Equal("Cuenta", AuditNames.EntityType(nameof(UserAccount)));
        Assert.Equal("Otro", AuditNames.EntityType("Otro"));
        Assert.Equal("Campo", AuditNames.Field("Campo"));
        Assert.Equal("Eliminación", AuditNames.Action(AuditAction.Deleted));
        Assert.Contains(nameof(Category), AuditNames.EntityTypes);
    }

    private AppDbContext CreateContext(Guid? user_id = null) => new(_options, _household_id, user_id);

    private async Task<List<AuditEntry>> ReadEntriesAsync(Guid entity_id)
    {
        await using var db_context = CreateContext();
        return (await db_context.AuditEntries.AsNoTracking().Where(entry => entry.EntityId == entity_id).ToListAsync())
            .OrderBy(entry => entry.OccurredAtUtc)
            .ThenBy(entry => entry.Id)
            .ToList();
    }

    private async Task<Guid> AddUserAsync(string username, UserRole role, string password_hash = "hash")
    {
        await using var db_context = CreateContext();
        var user = UserAccount.Create(_household_id, username, null, password_hash, _now, role).Value!;
        db_context.UserAccounts.Add(user);
        await db_context.SaveChangesAsync();
        return user.Id;
    }
}
