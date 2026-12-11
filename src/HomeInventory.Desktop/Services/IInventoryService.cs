using HomeInventory.Application.Attachments;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Application.Loans;
using HomeInventory.Application.Notifications;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Stock;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Loans;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Fachada que usa la pantalla de escritorio para ejecutar los casos de uso.
/// Cada operación abre un contexto nuevo para no compartir estado entre pantallas.
/// </summary>
public interface IInventoryService
{
    Guid HouseholdId { get; }

    /// <summary>Rol de la sesión; sin sesión (pruebas, servicios locales) es Administrador.</summary>
    HomeInventory.Domain.Users.UserRole CurrentRole => HomeInventory.Domain.Users.UserRole.Administrator;

    string DatabasePath { get; }

    Task<Result<IReadOnlyList<SpaceTreeItemDto>>> GetSpaceTreeAsync(CancellationToken cancellation_token = default);

    Task<Result<SpaceContentsDto>> GetSpaceContentsAsync(Guid space_id, CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<SpaceLayoutItemDto>>> GetSpaceLayoutAsync(
        Guid? root_space_id = null,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<SpaceWallDto>>> GetSpaceOpeningsAsync(
        Guid space_id,
        CancellationToken cancellation_token = default);

    Task<Result> SaveSpaceOpeningsAsync(
        SaveSpaceOpeningsCommand command,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<SpaceItemCountDto>>> GetSpaceItemCountsAsync(
        IReadOnlyCollection<Guid> space_ids,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<CategoryDto>>> GetCategoriesAsync(CancellationToken cancellation_token = default);

    Task<Result<UserPreferencesDto>> GetPreferencesAsync(CancellationToken cancellation_token = default);

    Task<Result<UserPreferencesDto>> UpdatePreferencesAsync(
        UpdatePreferencesCommand command,
        CancellationToken cancellation_token = default);

    Task<Result<SearchResultsDto>> SearchAsync(
        string search_text,
        ItemStatusFilter? status_filter = null,
        CancellationToken cancellation_token = default);

    /// <summary>Todos los artículos del hogar con su estado de stock y vencimiento.</summary>
    Task<Result<IReadOnlyList<ItemListRowDto>>> ListItemsAsync(CancellationToken cancellation_token = default);

    Task<Result<ItemDetailDto>> GetItemDetailAsync(Guid item_id, CancellationToken cancellation_token = default);

    Task<Result<MovementHistoryDto>> GetMovementHistoryAsync(Guid item_id, CancellationToken cancellation_token = default);

    Task<Result<Guid>> CreateItemAsync(CreateItemCommand command, CancellationToken cancellation_token = default);

    Task<Result> UpdateItemAsync(UpdateItemCommand command, CancellationToken cancellation_token = default);

    Task<Result> DeleteItemAsync(Guid item_id, CancellationToken cancellation_token = default);

    /// <summary>Elimina el artículo vaciando antes sus lotes con stock.</summary>
    Task<Result> DeleteItemWithLotsAsync(Guid item_id, CancellationToken cancellation_token = default);

    Task<Result> DeleteLotAsync(DeleteLotCommand command, CancellationToken cancellation_token = default);

    Task<Result<Guid>> AddStockAsync(AddStockCommand command, CancellationToken cancellation_token = default);

    Task<Result> RemoveStockAsync(RemoveStockCommand command, CancellationToken cancellation_token = default);

    Task<Result> AdjustStockAsync(AdjustStockCommand command, CancellationToken cancellation_token = default);

    Task<Result> TransferLotAsync(TransferLotCommand command, CancellationToken cancellation_token = default);

    Task<Result> MoveItemAsync(MoveItemCommand command, CancellationToken cancellation_token = default);

    Task<Result<Guid>> CreateSpaceAsync(CreateSpaceCommand command, CancellationToken cancellation_token = default);

    /// <summary>Duplica un espacio y sus subespacios, sin artículos, junto al original.</summary>
    Task<Result<Guid>> DuplicateSpaceAsync(DuplicateSpaceCommand command, CancellationToken cancellation_token = default);

    Task<Result<long>> UpdateSpaceAsync(UpdateSpaceCommand command, CancellationToken cancellation_token = default);

    Task<Result> MoveSpaceAsync(MoveSpaceCommand command, CancellationToken cancellation_token = default);

    Task<Result> DeleteSpaceAsync(
        Guid space_id,
        bool cascade = false,
        CancellationToken cancellation_token = default);

    Task<Result<AttachmentDto>> AttachItemPhotoAsync(
        Guid item_id,
        string file_path,
        CancellationToken cancellation_token = default);

    Task<Result<PhotoContentDto>> GetPrimaryItemPhotoAsync(
        Guid item_id,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<LoanDto>>> GetLoansAsync(
        LoanStatus? status = null,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<ContactDto>>> GetContactsAsync(
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<LendableLotDto>>> GetLendableLotsAsync(
        CancellationToken cancellation_token = default);

    Task<Result<ContactDto>> CreateContactAsync(
        CreateContactCommand command,
        CancellationToken cancellation_token = default);

    Task<Result<Guid>> LendItemAsync(
        LendItemCommand command,
        CancellationToken cancellation_token = default);

    Task<Result<Guid>> ReturnLoanAsync(
        ReturnLoanCommand command,
        CancellationToken cancellation_token = default);

    /// <summary>Borra de la lista un préstamo ya devuelto.</summary>
    Task<Result> DeleteLoanAsync(
        DeleteLoanCommand command,
        CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<NotificationDto>>> GetNotificationsAsync(
        bool only_unread = false,
        CancellationToken cancellation_token = default);

    Task<Result<int>> MarkAllNotificationsAsReadAsync(CancellationToken cancellation_token = default);

    Task<Result> MarkNotificationAsReadAsync(
        Guid notification_id,
        CancellationToken cancellation_token = default);

    Task<Result> SnoozeNotificationAsync(
        Guid notification_id,
        DateTimeOffset snoozed_until_utc,
        CancellationToken cancellation_token = default);

    Task<Result> DismissNotificationAsync(
        Guid notification_id,
        CancellationToken cancellation_token = default);
}
