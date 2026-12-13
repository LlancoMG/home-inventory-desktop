using System.Globalization;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Users;

namespace HomeInventory.Desktop.Presentation;

public static class DisplayText
{
    public static string ForUnit(UnitOfMeasure unit) =>
        unit switch
        {
            UnitOfMeasure.Unit => "unidad",
            UnitOfMeasure.Kilogram => "kg",
            UnitOfMeasure.Gram => "g",
            UnitOfMeasure.Liter => "L",
            UnitOfMeasure.Milliliter => "ml",
            UnitOfMeasure.Package => "paquete",
            _ => unit.ToString()
        };

    public static string ForTheme(ThemeMode theme) =>
        theme switch
        {
            ThemeMode.Dark => "Oscuro",
            ThemeMode.Light => "Claro",
            _ => theme.ToString()
        };

    public static string ForSpaceType(SpaceType type) =>
        type switch
        {
            SpaceType.Home => "Casa",
            SpaceType.Room => "Habitación",
            SpaceType.Furniture => "Mueble",
            SpaceType.Shelf => "Estante",
            SpaceType.Box => "Caja",
            _ => type.ToString()
        };

    public static string IconForSpaceType(SpaceType type) =>
        type switch
        {
            SpaceType.Home => "🏠",
            SpaceType.Room => "🚪",
            SpaceType.Furniture => "🗄️",
            SpaceType.Shelf => "📚",
            SpaceType.Box => "📦",
            _ => "•"
        };

    public static string ForQuantity(decimal quantity) =>
        quantity.ToString("0.##", CultureInfo.CurrentCulture);

    public static string ForExpiry(DateOnly? expiry_date, DateOnly today)
    {
        if (expiry_date is not DateOnly expiry)
        {
            return "Sin vencimiento";
        }

        var remaining_days = expiry.DayNumber - today.DayNumber;
        if (remaining_days < 0)
        {
            return $"Vencido hace {-remaining_days} día(s)";
        }

        if (remaining_days == 0)
        {
            return "Vence hoy";
        }

        return remaining_days <= 14
            ? $"Vence en {remaining_days} día(s)"
            : $"Vence el {expiry:dd/MM/yyyy}";
    }

    public static bool IsExpiringSoon(DateOnly? expiry_date, DateOnly today, int alert_days = 14) =>
        expiry_date is DateOnly expiry && expiry.DayNumber - today.DayNumber <= alert_days;
}
