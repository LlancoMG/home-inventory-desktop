using System.IO;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// La migración de roles es aditiva: las cuentas que ya existían quedan como
/// Administrador y no se pierde ninguna fila.
/// </summary>
public sealed class AddUserRolesMigrationTests
{
    private const string previous_migration = "20261209205511_RemoveRefreshTokens";

    [Fact]
    public async Task Migrate_ExistingAccounts_BecomeAdministrators()
    {
        var data_directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        var database = await InventoryDatabase.InitializeAsync(data_directory, seed_demo_data: false);
        try
        {
            var session = new SessionService(database, new Pbkdf2PasswordHasher());
            Assert.True((await session.RegisterAsync("ana", null, "clave1234")).IsSuccess);
            Assert.True((await session.RegisterAsync("beto", null, "clave1234")).IsSuccess);

            await using (var db_context = database.CreateContext())
            {
                await db_context.GetService<IMigrator>().MigrateAsync(previous_migration);
            }

            await using (var db_context = database.CreateContext())
            {
                await db_context.Database.MigrateAsync();
            }

            await using (var db_context = database.CreateContext())
            {
                var roles = await db_context.UserAccounts.Select(user => user.Role).ToListAsync();
                Assert.Equal(2, roles.Count);
                Assert.All(roles, role => Assert.Equal(UserRole.Administrator, role));
                Assert.Empty(await db_context.Database.GetPendingMigrationsAsync());
            }
        }
        finally
        {
            database.ClearPool();
            Directory.Delete(data_directory, recursive: true);
        }
    }
}
