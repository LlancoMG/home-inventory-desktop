using HomeInventory.Domain.Items;
using HomeInventory.Domain.Users;

namespace HomeInventory.Domain.Tests.Users;

public sealed class UserPreferenceTests
{
    private static readonly DateTimeOffset now = new(2026, 10, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_UsesDefaultsAndUserIdAsKey()
    {
        var user_id = Guid.NewGuid();

        var result = UserPreference.Create(Guid.NewGuid(), user_id);

        Assert.True(result.IsSuccess);
        var preference = result.Value!;
        Assert.Equal(user_id, preference.Id);
        Assert.Equal(user_id, preference.UserId);
        Assert.Equal(ThemeMode.Dark, preference.Theme);
        Assert.Equal("es", preference.Language);
        Assert.Equal(UnitOfMeasure.Unit, preference.DefaultUnit);
    }

    [Fact]
    public void Create_NormalizesLanguage()
    {
        var result = UserPreference.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            ThemeMode.Light,
            "  ES  ",
            UnitOfMeasure.Kilogram);

        Assert.True(result.IsSuccess);
        Assert.Equal(ThemeMode.Light, result.Value!.Theme);
        Assert.Equal("es", result.Value.Language);
        Assert.Equal(UnitOfMeasure.Kilogram, result.Value.DefaultUnit);
    }

    [Fact]
    public void Create_RejectsEmptyIdentifiers()
    {
        var without_household = UserPreference.Create(Guid.Empty, Guid.NewGuid());
        var without_user = UserPreference.Create(Guid.NewGuid(), Guid.Empty);

        Assert.Equal("UserPreference.HouseholdRequired", without_household.Error!.Code);
        Assert.Equal("UserPreference.UserRequired", without_user.Error!.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsEmptyLanguage(string language)
    {
        var result = UserPreference.Create(Guid.NewGuid(), Guid.NewGuid(), language: language);

        Assert.False(result.IsSuccess);
        Assert.Equal("UserPreference.LanguageRequired", result.Error!.Code);
    }

    [Fact]
    public void Create_RejectsTooLongLanguage()
    {
        var result = UserPreference.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            language: new string('a', 11));

        Assert.False(result.IsSuccess);
        Assert.Equal("UserPreference.LanguageTooLong", result.Error!.Code);
    }

    [Fact]
    public void Create_RejectsInvalidThemeAndUnit()
    {
        var invalid_theme = UserPreference.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            theme: (ThemeMode)99);
        var invalid_unit = UserPreference.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            unit: (UnitOfMeasure)99);

        Assert.Equal("UserPreference.InvalidTheme", invalid_theme.Error!.Code);
        Assert.Equal("UserPreference.InvalidUnit", invalid_unit.Error!.Code);
    }

    [Fact]
    public void Update_ChangesPreferencesAndVersion()
    {
        var preference = UserPreference.Create(Guid.NewGuid(), Guid.NewGuid()).Value!;

        var result = preference.Update(
            ThemeMode.Light,
            " EN ",
            UnitOfMeasure.Liter,
            now);

        Assert.True(result.IsSuccess);
        Assert.Equal(ThemeMode.Light, preference.Theme);
        Assert.Equal("en", preference.Language);
        Assert.Equal(UnitOfMeasure.Liter, preference.DefaultUnit);
        Assert.Equal(2, preference.Version);
        Assert.Equal(now, preference.UpdatedAtUtc);
    }

    [Fact]
    public void Update_RejectsInvalidValuesWithoutChangingState()
    {
        var preference = UserPreference.Create(Guid.NewGuid(), Guid.NewGuid()).Value!;

        var result = preference.Update(ThemeMode.Dark, "es", (UnitOfMeasure)99, now);

        Assert.False(result.IsSuccess);
        Assert.Equal("UserPreference.InvalidUnit", result.Error!.Code);
        Assert.Equal(UnitOfMeasure.Unit, preference.DefaultUnit);
        Assert.Equal(1, preference.Version);
    }
}
