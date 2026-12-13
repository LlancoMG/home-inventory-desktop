using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Operaciones de inventario que el asistente puede ejecutar en nombre de un
/// chat autorizado. La implementación de escritorio usa los casos de uso de
/// Application, no la API local.
/// </summary>
public interface IAssistantInventory
{
    Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
        string query,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<AssistantDestination>>> ListRecentDestinationsAsync(
        int limit,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<AssistantDestination>>> FindDestinationsAsync(
        string query,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<AssistantCategoryOption>>> ListCategoriesAsync(
        CancellationToken cancellation_token = default);

    Task<Result<Guid>> CreateItemAsync(
        AssistantNewItem item,
        CancellationToken cancellation_token = default);

    Task<Result> AddStockAsync(
        AssistantStockAddition addition,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<AssistantFoodItem>>> ListFoodItemsAsync(
        int limit,
        CancellationToken cancellation_token = default);

    Task<Result<AssistantExpiryReport>> ListExpiringAsync(
        int? days,
        CancellationToken cancellation_token = default);

    /// <summary>
    /// Adjunta una foto (ya saneada y recortada) a un artículo. Se guarda
    /// cifrada con el resto de las fotos de la app; si es la primera, queda
    /// como principal.
    /// </summary>
    Task<Result> AttachItemPhotoAsync(
        Guid item_id,
        AssistantPhotoContent photo,
        CancellationToken cancellation_token = default);

    Task<Result> UpdateItemAsync(
        AssistantItemUpdate update,
        CancellationToken cancellation_token = default);

    Task<Result> SetItemQuantityAsync(
        Guid item_id,
        decimal quantity,
        UnitOfMeasure unit,
        CancellationToken cancellation_token = default);

    Task<Result> SetItemExpiryAsync(
        Guid item_id,
        DateOnly expiry_date,
        CancellationToken cancellation_token = default);

    Task<Result> ChangeItemCategoryAsync(
        Guid item_id,
        Guid category_id,
        CancellationToken cancellation_token = default);

    Task<Result> DeleteItemAsync(
        Guid item_id,
        CancellationToken cancellation_token = default);

    Task<Result> MoveItemAsync(
        Guid item_id,
        Guid destination_space_id,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<AssistantContact>>> ListContactsAsync(
        CancellationToken cancellation_token = default);

    Task<Result<AssistantContact>> CreateContactAsync(
        string name,
        CancellationToken cancellation_token = default);

    /// <summary>
    /// Registra el préstamo de una cantidad de un lote: descuenta el stock y
    /// deja el préstamo abierto, igual que la pantalla de Préstamos.
    /// </summary>
    Task<Result<Guid>> LendAsync(
        AssistantNewLoan loan,
        CancellationToken cancellation_token = default);

    /// <summary>Préstamos sin devolver, los más próximos a vencer primero.</summary>
    Task<Result<IReadOnlyList<AssistantLoanInfo>>> ListOpenLoansAsync(
        CancellationToken cancellation_token = default);

    /// <summary>
    /// Registra la devolución completa: repone la cantidad en el espacio
    /// indicado, igual que la pantalla de Préstamos.
    /// </summary>
    Task<Result> ReturnLoanAsync(
        Guid loan_id,
        Guid destination_space_id,
        CancellationToken cancellation_token = default);

    /// <summary>
    /// Avisos pendientes del centro de notificaciones, los mismos que el bot
    /// manda según el horario, para pedirlos en cualquier momento.
    /// </summary>
    Task<Result<IReadOnlyList<HomeInventory.Application.Notifications.NotificationDto>>> ListNotificationsAsync(
        CancellationToken cancellation_token = default);
}
