using HomeInventory.Application.Categories;
using HomeInventory.Application.Items;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Services;

public sealed record ItemEditorContext(
    IReadOnlyList<CategoryDto> Categories,
    IReadOnlyList<SpaceOption> Spaces,
    Guid? DefaultSpaceId,
    bool IsEdit,
    ItemDetailDto? ExistingItem,
    UnitOfMeasure DefaultUnit = UnitOfMeasure.Unit,
    Guid? DefaultCategoryId = null,
    IReadOnlyList<ItemListRowDto>? KnownItems = null);

public sealed record ItemEditorResult(
    Guid CategoryId,
    string Name,
    string Description,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    Guid SpaceId,
    decimal Quantity,
    DateOnly? ExpiryDate,
    string? Brand,
    string? Barcode,
    IReadOnlyDictionary<string, string>? ExtraData = null,
    bool AddAnother = false);

public sealed record SpaceEditorContext(
    IReadOnlyList<SpaceType> AllowedTypes,
    SpaceType SuggestedType,
    Guid? ParentId,
    string ParentName,
    int SiblingCount,
    bool IsEdit = false,
    SpaceDto? ExistingSpace = null,
    IReadOnlyList<SpaceOption>? MoveTargets = null,
    decimal? SuggestedPositionX = null,
    decimal? SuggestedPositionZ = null,
    SpaceShapeKind SuggestedShapeKind = SpaceShapeKind.Rectangle,
    decimal? SuggestedWidth = null,
    decimal? SuggestedHeight = null,
    decimal? SuggestedDepth = null,
    string SuggestedShapePoints = "");

public sealed record SpaceEditorResult(
    SpaceType Type,
    string Name,
    string Description,
    string Color,
    decimal Width,
    decimal Height,
    decimal Depth,
    decimal PositionX,
    decimal PositionZ,
    Guid? ParentId = null,
    SpaceShapeKind ShapeKind = SpaceShapeKind.Rectangle,
    string ShapePoints = "",
    bool PlaceAutomatically = false);

public interface IDialogService
{
    bool Confirm(string title, string message);

    /// <summary>
    /// Pide un texto al usuario. Devuelve <c>null</c> si cancela; el texto se
    /// devuelve sin espacios sobrantes y nunca vacío.
    /// </summary>
    string? PromptText(string title, string message, string initial_value);

    void ShowError(string message);

    void ShowInfo(string message);

    string? PickImageFile();

    ItemEditorResult? ShowItemEditor(ItemEditorContext context);

    SpaceEditorResult? ShowSpaceEditor(SpaceEditorContext context);

    bool ShowChangePassword();

    bool ShowPreferences();

    bool ShowLoans();

    bool ShowNotifications();

    // Paneles desplegables de la barra superior. Terminan cuando el panel se
    // cierra y devuelven si hubo cambios (o si se guardó). Por defecto usan
    // las ventanas de siempre, para los servicios que no tienen contenedor.

    Task<bool> ShowLoansPanelAsync() => Task.FromResult(ShowLoans());

    Task<bool> ShowNotificationsPanelAsync() => Task.FromResult(ShowNotifications());

    Task<bool> ShowPreferencesPanelAsync() => Task.FromResult(ShowPreferences());

    Task<bool> ShowAccountPanelAsync() => Task.FromResult(ShowChangePassword());

    /// <summary>Panel «Seguridad y respaldo». Sin contenedor de paneles no hace nada.</summary>
    Task ShowSecurityPanelAsync() => Task.CompletedTask;

    /// <summary>Panel «Auditoría» (solo administradores). Sin contenedor de paneles no hace nada.</summary>
    Task ShowAuditPanelAsync() => Task.CompletedTask;

    /// <summary>
    /// Panel «Artículos» con todos los artículos del hogar. Devuelve el que se
    /// eligió para ubicarlo en el plano, o <c>null</c> si se cerró sin elegir.
    /// </summary>
    Task<HomeInventory.Application.Search.SearchResultDto?> ShowItemsPanelAsync() =>
        Task.FromResult<HomeInventory.Application.Search.SearchResultDto?>(null);

    /// <summary>
    /// Abre la vista 3D del espacio indicado a partir de su diseño completo
    /// (posiciones absolutas). Si hay un resultado de búsqueda, se resalta y la
    /// cámara vuela hasta él.
    /// </summary>
    void ShowScene3D(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        Guid? highlight_space_id = null);
}
