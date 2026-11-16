namespace HomeInventory.Application.Search;

/// <summary>
/// Puerto para actualizar el índice de búsqueda después de crear o editar un
/// artículo. La implementación concreta vive en Infrastructure.
/// </summary>
public interface IItemSearchIndexer
{
    Task IndexItemAsync(Guid item_id, CancellationToken cancellation_token = default);
}
