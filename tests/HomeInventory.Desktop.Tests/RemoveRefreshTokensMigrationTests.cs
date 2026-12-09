using System.IO;
using HomeInventory.Desktop.Data;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Comprueba sobre una base SQLCipher real que la migración que retira
/// <c>refresh_tokens</c> (ADR-024) no toca los datos del inventario.
/// </summary>
public sealed class RemoveRefreshTokensMigrationTests
{
    private const string previous_migration = "20261201144738_AddWallPerimeterInitialization";
    private const string remove_migration = "20261209205511_RemoveRefreshTokens";

    private static readonly string[] inventory_tables =
    [
        "households", "spaces", "space_walls", "space_doors", "categories", "category_fields",
        "items", "stock_lots", "stock_movements", "attachments", "user_accounts",
        "user_preferences", "contacts", "loans", "notifications", "alert_settings"
    ];

    [Fact]
    public async Task Migrate_DatabaseWithRefreshTokens_DropsOnlyThatTableAndKeepsInventory()
    {
        var data_directory = Path.Combine(
            Path.GetTempPath(),
            "home-inventory-desktop-tests",
            Guid.NewGuid().ToString("N"));
        var database = await InventoryDatabase.InitializeAsync(data_directory, seed_demo_data: true);
        try
        {
            await using (var db_context = database.CreateContext())
            {
                var migrator = db_context.GetService<IMigrator>();
                await migrator.MigrateAsync(previous_migration);
                Assert.True(await TableExistsAsync(db_context, "refresh_tokens"));
                await InsertRefreshTokenAsync(db_context);
            }

            Dictionary<string, int> counts_before;
            await using (var db_context = database.CreateContext())
            {
                counts_before = await CountRowsAsync(db_context);
                Assert.True(counts_before["spaces"] > 0);
                Assert.True(counts_before["items"] > 0);
                Assert.Equal(1, await CountAsync(db_context, "refresh_tokens"));

                await db_context.Database.MigrateAsync();
            }

            await using (var db_context = database.CreateContext())
            {
                Assert.False(await TableExistsAsync(db_context, "refresh_tokens"));
                Assert.Contains(remove_migration, await db_context.Database.GetAppliedMigrationsAsync());
                Assert.Empty(await db_context.Database.GetPendingMigrationsAsync());
                Assert.Equal(counts_before, await CountRowsAsync(db_context));
            }
        }
        finally
        {
            database.ClearPool();
            DeleteDirectory(data_directory);
        }
    }

    private static async Task InsertRefreshTokenAsync(AppDbContext db_context)
    {
        var now = DateTimeOffset.UtcNow.ToString("O");
        await db_context.Database.ExecuteSqlRawAsync(
            "INSERT INTO refresh_tokens (Id, CreatedAtUtc, ExpiresAtUtc, HouseholdId, TokenHash, UpdatedAtUtc, UserId, Version) " +
            "VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, 1)",
            Guid.NewGuid().ToString().ToUpperInvariant(),
            now,
            now,
            Guid.NewGuid().ToString().ToUpperInvariant(),
            "hash-de-prueba",
            now,
            Guid.NewGuid().ToString().ToUpperInvariant());
    }

    private static async Task<Dictionary<string, int>> CountRowsAsync(AppDbContext db_context)
    {
        var counts = new Dictionary<string, int>();
        foreach (var table in inventory_tables)
        {
            counts[table] = await CountAsync(db_context, table);
        }

        return counts;
    }

    // Los nombres de tabla son constantes de esta prueba, no entrada del usuario.
    private static Task<int> CountAsync(AppDbContext db_context, string table)
    {
        var count_sql = string.Concat("SELECT COUNT(*) AS \"Value\" FROM \"", table, "\"");
        return db_context.Database.SqlQueryRaw<int>(count_sql).SingleAsync();
    }

    private static async Task<bool> TableExistsAsync(AppDbContext db_context, string table)
    {
        var count = await db_context.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = {0}",
                table)
            .SingleAsync();
        return count == 1;
    }

    private static void DeleteDirectory(string data_directory)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(data_directory))
                {
                    Directory.Delete(data_directory, recursive: true);
                }

                return;
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(50);
            }
        }
    }
}
