using HomeInventory.Domain.Households;

namespace HomeInventory.Domain.Tests.Households;

public sealed class HouseholdTests
{
    private static readonly DateTimeOffset now = new(2026, 10, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_UsesHouseholdIdAsOwnId()
    {
        var household_id = Guid.NewGuid();

        var result = Household.Create(household_id, "  Mi hogar  ");

        Assert.True(result.IsSuccess);
        var household = result.Value!;
        Assert.Equal(household_id, household.Id);
        Assert.Equal(household_id, household.HouseholdId);
        Assert.Equal("Mi hogar", household.Name);
        Assert.Equal(Household.default_max_accounts, household.MaxAccounts);
        Assert.Equal(1, household.Version);
    }

    [Fact]
    public void Create_RejectsEmptyHouseholdId()
    {
        var result = Household.Create(Guid.Empty, "Mi hogar");

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.IdRequired", result.Error!.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_RejectsEmptyName(string name)
    {
        var result = Household.Create(Guid.NewGuid(), name);

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.NameRequired", result.Error!.Code);
    }

    [Fact]
    public void Create_RejectsTooLongName()
    {
        var result = Household.Create(Guid.NewGuid(), new string('a', 201));

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.NameTooLong", result.Error!.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void Create_RejectsMaxAccountsOutOfRange(int max_accounts)
    {
        var result = Household.Create(Guid.NewGuid(), "Mi hogar", max_accounts);

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.MaxAccountsOutOfRange", result.Error!.Code);
    }

    [Fact]
    public void UpdateSettings_ChangesNameAndLimit()
    {
        var household = Household.Create(Guid.NewGuid(), "Mi hogar").Value!;

        var result = household.UpdateSettings("Casa de Ana", 8, now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Casa de Ana", household.Name);
        Assert.Equal(8, household.MaxAccounts);
        Assert.Equal(2, household.Version);
        Assert.Equal(now, household.UpdatedAtUtc);
    }

    [Fact]
    public void UpdateSettings_RejectsInvalidLimit()
    {
        var household = Household.Create(Guid.NewGuid(), "Mi hogar").Value!;

        var result = household.UpdateSettings("Mi hogar", 0, now);

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.MaxAccountsOutOfRange", result.Error!.Code);
        Assert.Equal(Household.default_max_accounts, household.MaxAccounts);
    }

    [Fact]
    public void CanAddAccount_RespectsConfiguredLimit()
    {
        var household = Household.Create(Guid.NewGuid(), "Mi hogar", 2).Value!;

        Assert.True(household.CanAddAccount(0));
        Assert.True(household.CanAddAccount(1));
        Assert.False(household.CanAddAccount(2));
        Assert.False(household.CanAddAccount(3));
    }
}
