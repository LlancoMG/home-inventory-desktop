using HomeInventory.Domain.Spaces;

namespace HomeInventory.Domain.Tests.Spaces;

public sealed class SpaceTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000001");

    [Fact]
    public void Create_HomeWithoutParent_CreatesSpace()
    {
        var result = Space.Create(household_id, SpaceType.Home, "Mi casa", null, null);

        Assert.True(result.IsSuccess);
        Assert.Equal(SpaceType.Home, result.Value!.Type);
        Assert.Null(result.Value.ParentId);
    }

    [Fact]
    public void Create_RoomInsideHome_CreatesSpace()
    {
        var result = Space.Create(household_id, SpaceType.Room, "Cocina", SpaceType.Home, Guid.NewGuid());

        Assert.True(result.IsSuccess);
        Assert.Equal("Cocina", result.Value!.Name);
    }

    [Fact]
    public void Create_InvalidParent_ReturnsFailure()
    {
        var result = Space.Create(household_id, SpaceType.Shelf, "Estante", SpaceType.Room, Guid.NewGuid());

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.InvalidParent", result.Error!.Code);
    }

    [Fact]
    public void Create_EmptyName_ReturnsFailure()
    {
        var result = Space.Create(household_id, SpaceType.Home, " ", null, null);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.NameRequired", result.Error!.Code);
    }

    [Fact]
    public void MoveTo_Self_ReturnsFailureAndKeepsParent()
    {
        var space = Space.Create(household_id, SpaceType.Home, "Mi casa", null, null).Value!;
        var original_version = space.Version;

        var result = space.MoveTo(space.Id, null, DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal(original_version, space.Version);
        Assert.Null(space.ParentId);
    }

    [Fact]
    public void MoveTo_ValidParent_UpdatesParentAndVersion()
    {
        var space = Space.Create(household_id, SpaceType.Room, "Cocina", SpaceType.Home, Guid.NewGuid()).Value!;
        var new_parent_id = Guid.NewGuid();
        var original_version = space.Version;

        var result = space.MoveTo(new_parent_id, SpaceType.Home, DateTimeOffset.UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(new_parent_id, space.ParentId);
        Assert.Equal(original_version + 1, space.Version);
    }

    [Fact]
    public void MoveTo_Descendant_ReturnsFailureAndKeepsParent()
    {
        var home_id = Guid.NewGuid();
        var space = Space.Create(household_id, SpaceType.Room, "Cocina", SpaceType.Home, home_id).Value!;
        var descendant_id = Guid.NewGuid();
        var original_version = space.Version;

        var result = space.MoveTo(descendant_id, SpaceType.Home, new HashSet<Guid> { descendant_id }, DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.CannotContainDescendant", result.Error!.Code);
        Assert.Equal(home_id, space.ParentId);
        Assert.Equal(original_version, space.Version);
    }

    [Fact]
    public void UpdateDetails_ValidData_UpdatesPropertiesAndIncrementsVersion()
    {
        var space = Space.Create(household_id, SpaceType.Home, "Casa", null, null).Value!;
        var original_version = space.Version;

        var result = space.UpdateDetails("Nueva Casa", "Descripción", 2, DateTimeOffset.UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal("Nueva Casa", space.Name);
        Assert.Equal("Descripción", space.Description);
        Assert.Equal(2, space.SortOrder);
        Assert.Equal(original_version + 1, space.Version);
    }

    [Fact]
    public void UpdateDetails_EmptyName_ReturnsFailure()
    {
        var space = Space.Create(household_id, SpaceType.Home, "Casa", null, null).Value!;

        var result = space.UpdateDetails("   ", "Desc", 1, DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.NameRequired", result.Error!.Code);
    }
}
