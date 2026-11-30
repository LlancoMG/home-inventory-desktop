namespace HomeInventory.Domain.Spaces;

/// <summary>
/// Reglas compartidas por las paredes y las puertas del editor. Se usan tanto
/// en el dominio como en los formularios de escritorio para validar antes de
/// guardar y explicar el error con el mismo texto.
/// </summary>
public static class SpaceOpeningRules
{
    public const decimal minimum_wall_length_centimeters = 10;

    public const decimal maximum_wall_length_centimeters = 100000;

    public const decimal minimum_thickness_centimeters = 1;

    public const decimal maximum_thickness_centimeters = 100;

    public const decimal minimum_height_centimeters = 10;

    public const decimal maximum_height_centimeters = 1000;

    public const decimal minimum_door_width_centimeters = 10;

    public const decimal maximum_door_width_centimeters = 500;

    public const decimal door_fit_tolerance_centimeters = 0.01m;

    public static decimal CalculateLength(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z)
    {
        var delta_x = end_x - start_x;
        var delta_z = end_z - start_z;
        return (decimal)Math.Sqrt((double)((delta_x * delta_x) + (delta_z * delta_z)));
    }

    public static bool TryValidateWall(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z,
        decimal thickness,
        decimal height,
        out string error_code,
        out string error_message)
    {
        var length = CalculateLength(start_x, start_z, end_x, end_z);
        if (length < minimum_wall_length_centimeters
            || length > maximum_wall_length_centimeters)
        {
            error_code = "SpaceWall.InvalidLength";
            error_message = $"La pared debe medir entre {minimum_wall_length_centimeters} y {maximum_wall_length_centimeters} cm.";
            return false;
        }

        if (thickness < minimum_thickness_centimeters
            || thickness > maximum_thickness_centimeters)
        {
            error_code = "SpaceWall.InvalidThickness";
            error_message = $"El grosor de la pared debe estar entre {minimum_thickness_centimeters} y {maximum_thickness_centimeters} cm.";
            return false;
        }

        if (height < minimum_height_centimeters || height > maximum_height_centimeters)
        {
            error_code = "SpaceWall.InvalidHeight";
            error_message = $"La altura de la pared debe estar entre {minimum_height_centimeters} y {maximum_height_centimeters} cm.";
            return false;
        }

        error_code = string.Empty;
        error_message = string.Empty;
        return true;
    }

    public static bool TryValidateDoor(
        decimal offset_centimeters,
        decimal width,
        decimal height,
        decimal wall_length,
        decimal wall_height,
        out string error_code,
        out string error_message)
    {
        if (offset_centimeters < 0)
        {
            error_code = "SpaceDoor.InvalidOffset";
            error_message = "La puerta no puede empezar antes del inicio de la pared.";
            return false;
        }

        if (width < minimum_door_width_centimeters
            || width > maximum_door_width_centimeters)
        {
            error_code = "SpaceDoor.InvalidWidth";
            error_message = $"El ancho de la puerta debe estar entre {minimum_door_width_centimeters} y {maximum_door_width_centimeters} cm.";
            return false;
        }

        if (height <= 0 || height > wall_height)
        {
            error_code = "SpaceDoor.InvalidHeight";
            error_message = "La altura de la puerta debe ser mayor que cero y no superar la pared.";
            return false;
        }

        if (offset_centimeters + width > wall_length + door_fit_tolerance_centimeters)
        {
            error_code = "SpaceDoor.OutsideWall";
            error_message = "La puerta debe quedar dentro de la pared.";
            return false;
        }

        error_code = string.Empty;
        error_message = string.Empty;
        return true;
    }
}
