using HomeInventory.Application.Common;

namespace HomeInventory.Application.Search;

public static class SearchErrors
{
    public static readonly Error EmptySearchText = new("Search.EmptySearchText", "El texto de búsqueda no puede estar vacío.", ErrorType.Validation);
}
