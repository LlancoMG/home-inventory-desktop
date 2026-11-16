using HomeInventory.Domain.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Users;

public enum ThemeMode
{
    Dark,
    Light
}

/// <summary>
/// Preferencias de una cuenta. La fila usa el identificador del usuario como
/// clave para que exista como máximo una configuración por cuenta.
/// </summary>
public sealed class UserPreference : Entity
{
    public const string default_language = "es";
    public const ThemeMode default_theme = ThemeMode.Dark;
    public const UnitOfMeasure default_unit = UnitOfMeasure.Unit;

    private UserPreference() : base()
    {
        Language = default_language;
        Theme = default_theme;
        DefaultUnit = default_unit;
    }

    private UserPreference(
        Guid household_id,
        Guid user_id,
        ThemeMode theme,
        string language,
        UnitOfMeasure default_unit) : base(household_id, user_id)
    {
        UserId = user_id;
        Theme = theme;
        Language = language;
        DefaultUnit = default_unit;
    }

    public Guid UserId { get; private set; }

    public ThemeMode Theme { get; private set; }

    public string Language { get; private set; }

    public UnitOfMeasure DefaultUnit { get; private set; }

    public static DomainResult<UserPreference> Create(
        Guid household_id,
        Guid user_id,
        ThemeMode theme = default_theme,
        string language = default_language,
        UnitOfMeasure unit = default_unit)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<UserPreference>.Failure(
                "UserPreference.HouseholdRequired",
                "El hogar de la cuenta es obligatorio.");
        }

        if (user_id == Guid.Empty)
        {
            return DomainResult<UserPreference>.Failure(
                "UserPreference.UserRequired",
                "El usuario de la preferencia es obligatorio.");
        }

        var validation = Validate(theme, language, unit);
        if (!validation.IsSuccess)
        {
            return DomainResult<UserPreference>.Failure(validation.Error!.Code, validation.Error.Message);
        }

        return DomainResult<UserPreference>.Success(new UserPreference(
            household_id,
            user_id,
            theme,
            NormalizeLanguage(language),
            unit));
    }

    public DomainResult<UserPreference> Update(
        ThemeMode theme,
        string language,
        UnitOfMeasure default_unit,
        DateTimeOffset occurred_at_utc)
    {
        var validation = Validate(theme, language, default_unit);
        if (!validation.IsSuccess)
        {
            return DomainResult<UserPreference>.Failure(validation.Error!.Code, validation.Error.Message);
        }

        Theme = theme;
        Language = NormalizeLanguage(language);
        DefaultUnit = default_unit;
        MarkUpdated(occurred_at_utc);
        return DomainResult<UserPreference>.Success(this);
    }

    private static DomainResult<bool> Validate(
        ThemeMode theme,
        string language,
        UnitOfMeasure default_unit)
    {
        if (!Enum.IsDefined(theme))
        {
            return DomainResult<bool>.Failure(
                "UserPreference.InvalidTheme",
                "El tema seleccionado no es válido.");
        }

        if (string.IsNullOrWhiteSpace(language))
        {
            return DomainResult<bool>.Failure(
                "UserPreference.LanguageRequired",
                "El idioma es obligatorio.");
        }

        if (language.Trim().Length > 10)
        {
            return DomainResult<bool>.Failure(
                "UserPreference.LanguageTooLong",
                "El idioma no puede superar los 10 caracteres.");
        }

        if (!Enum.IsDefined(default_unit))
        {
            return DomainResult<bool>.Failure(
                "UserPreference.InvalidUnit",
                "La unidad por defecto no es válida.");
        }

        return DomainResult<bool>.Success(true);
    }

    private static string NormalizeLanguage(string language) =>
        language.Trim().ToLowerInvariant();
}
