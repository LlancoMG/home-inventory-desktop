using HomeInventory.Application.Common;

namespace HomeInventory.Application.Categories;

public static class CategoryErrors
{
    public static readonly Error NotFound = new("Category.NotFound", "No se encontró la categoría.", ErrorType.NotFound);
    public static readonly Error NameRequired = new("Category.NameRequired", "El nombre de la categoría es obligatorio.", ErrorType.Validation);
    public static readonly Error NameAlreadyExists = new("Category.NameAlreadyExists", "Ya existe una categoría con ese nombre en este hogar.", ErrorType.Conflict);
    public static readonly Error InvalidExpiryAlert = new("Category.InvalidExpiryAlert", "Los días de aviso no pueden ser negativos.", ErrorType.Validation);
    public static readonly Error KeyRequired = new("CategoryField.KeyRequired", "La clave del campo es obligatoria.", ErrorType.Validation);
    public static readonly Error LabelRequired = new("CategoryField.LabelRequired", "La etiqueta del campo es obligatoria.", ErrorType.Validation);
    public static readonly Error DuplicateKey = new("CategoryField.DuplicateKey", "La categoría ya tiene un campo con esa clave.", ErrorType.Conflict);
    public static readonly Error OptionsRequired = new("CategoryField.OptionsRequired", "Un campo de opciones debe tener al menos una opción.", ErrorType.Validation);
    public static readonly Error InvalidOrder = new("CategoryField.InvalidOrder", "El orden no puede ser negativo.", ErrorType.Validation);
}
