using HomeInventory.Application.Attachments;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Stock;
using HomeInventory.Application.Users;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Fachada que usa la pantalla de escritorio para ejecutar los casos de uso.
/// Cada operación abre un contexto nuevo para no compartir estado entre pantallas.
/// </summary>
public interface IInventoryService
{
    Guid HouseholdId { get; }

    string DatabasePath { get; }

    Task<Result<IReadOnlyList<SpaceTreeItemDto>>> GetSpaceTreeAsync(CancellationToken cancellation_token = default);

    Task<Result<SpaceContentsDto>> GetSpaceContentsAsync(Guid space_id, CancellationToken cancellation_token = default);

    Task<Result<IReadOnlyList<SpaceLayoutItemDto>>> GetSpaceLayoutAsync(
        Guid? root_space_id = null,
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

    Task<Result<ItemDetailDto>> GetItemDetailAsync(Guid item_id, CancellationToken cancellation_token = default);

    Task<Result<MovementHistoryDto>> GetMovementHistoryAsync(Guid item_id, CancellationToken cancellation_token = default);

    Task<Result<Guid>> CreateItemAsync(CreateItemCommand command, CancellationToken cancellation_token = default);

    Task<Result> UpdateItemAsync(UpdateItemCommand command, CancellationToken cancellation_token = default);

    Task<Result> DeleteItemAsync(Guid item_id, CancellationToken cancellation_token = default);

    Task<Result<Guid>> AddStockAsync(AddStockCommand command, CancellationToken cancellation_token = default);

    Task<Result> RemoveStockAsync(RemoveStockCommand command, CancellationToken cancellation_token = default);

    Task<Result> AdjustStockAsync(AdjustStockCommand command, CancellationToken cancellation_token = default);

    Task<Result> TransferLotAsync(TransferLotCommand command, CancellationToken cancellation_token = default);

    Task<Result> MoveItemAsync(MoveItemCommand command, CancellationToken cancellation_token = default);

    Task<Result<Guid>> CreateSpaceAsync(CreateSpaceCommand command, CancellationToken cancellation_token = default);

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
}
