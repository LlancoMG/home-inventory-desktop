using HomeInventory.Application.Common;

namespace HomeInventory.Application.Spaces;

public static class SpaceErrors
{
    public static readonly Error NotFound = new("Space.NotFound", "No se encontró el espacio.", ErrorType.NotFound);
    public static readonly Error ParentNotFound = new("Space.ParentNotFound", "No se encontró el espacio padre.", ErrorType.NotFound);
    public static readonly Error InvalidParent = new("Space.InvalidParent", "La jerarquía del espacio no es válida.", ErrorType.Validation);
    public static readonly Error NameRequired = new("Space.NameRequired", "El nombre del espacio es obligatorio.", ErrorType.Validation);
    public static readonly Error CannotContainItself = new("Space.CannotContainItself", "Un espacio no puede contenerse a sí mismo.", ErrorType.Validation);
    public static readonly Error CannotContainDescendant = new("Space.CannotContainDescendant", "Un espacio no puede moverse dentro de uno de sus descendientes.", ErrorType.Validation);
    public static readonly Error HasContent = new("Space.HasContent", "El espacio contiene elementos o subespacios y no se indicó eliminación en cascada.", ErrorType.Conflict);
    public static readonly Error ColorRequired = new("Space.ColorRequired", "El color del espacio es obligatorio.", ErrorType.Validation);
    public static readonly Error InvalidRotation = new("Space.InvalidRotation", "La rotación debe estar entre 0 y 359,99 grados.", ErrorType.Validation);
    public static readonly Error CycleDetected = new("Space.CycleDetected", "La jerarquía de espacios contiene un ciclo.", ErrorType.Conflict);
}
