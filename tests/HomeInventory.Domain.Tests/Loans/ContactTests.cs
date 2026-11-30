using HomeInventory.Domain.Loans;

namespace HomeInventory.Domain.Tests.Loans;

public sealed class ContactTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000001");

    [Fact]
    public void Create_ValidContact_NormalizesFields()
    {
        var result = Contact.Create(household_id, "  Ana Pérez  ", "  555-1234  ", "  Vecina  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("Ana Pérez", result.Value!.Name);
        Assert.Equal("555-1234", result.Value.Phone);
        Assert.Equal("Vecina", result.Value.Notes);
        Assert.Equal(household_id, result.Value.HouseholdId);
        Assert.Equal(1, result.Value.Version);
    }

    [Fact]
    public void Create_WithoutOptionalFields_StoresNull()
    {
        var result = Contact.Create(household_id, "Ana", "   ", "");

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value!.Phone);
        Assert.Null(result.Value.Notes);
    }

    [Fact]
    public void Create_EmptyName_ReturnsFailure()
    {
        var result = Contact.Create(household_id, "   ");

        Assert.False(result.IsSuccess);
        Assert.Equal("Contact.NameRequired", result.Error!.Code);
    }

    [Fact]
    public void Create_EmptyHousehold_ReturnsFailure()
    {
        var result = Contact.Create(Guid.Empty, "Ana");

        Assert.False(result.IsSuccess);
        Assert.Equal("Contact.InvalidOwner", result.Error!.Code);
    }

    [Fact]
    public void Update_ValidData_ChangesFieldsAndVersion()
    {
        var contact = Contact.Create(household_id, "Ana", "555", "Vecina").Value!;
        var original_version = contact.Version;

        var result = contact.Update("  Ana Gómez  ", null, "  Hermana  ", DateTimeOffset.UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal("Ana Gómez", contact.Name);
        Assert.Null(contact.Phone);
        Assert.Equal("Hermana", contact.Notes);
        Assert.Equal(original_version + 1, contact.Version);
    }

    [Fact]
    public void Update_EmptyName_ReturnsFailureAndKeepsTheData()
    {
        var contact = Contact.Create(household_id, "Ana", "555", "Vecina").Value!;
        var original_version = contact.Version;

        var result = contact.Update(" ", "555", "Vecina", DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal("Contact.NameRequired", result.Error!.Code);
        Assert.Equal("Ana", contact.Name);
        Assert.Equal(original_version, contact.Version);
    }
}
