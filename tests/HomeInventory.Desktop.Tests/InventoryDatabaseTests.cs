using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class InventoryDatabaseTests
{
    [Fact]
    public async Task Initialize_CreatesDefaultHousehold()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await using var db_context = context.Database.CreateContext();

        var household = await db_context.Households.SingleAsync();

        Assert.Equal(context.Database.HouseholdId, household.Id);
        Assert.Equal(context.Database.HouseholdId, household.HouseholdId);
        Assert.Equal("Mi hogar", household.Name);
        Assert.Equal(5, household.MaxAccounts);
    }
}
