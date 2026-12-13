using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Stock;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Users;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace HomeInventory.Desktop.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private const double base_plan_scale = 0.4;
    private const double plan_rotation_step_degrees = 15;

    private readonly IInventoryService _inventory_service;
    private readonly IDialogService _dialog_service;
    private readonly IThemeService _theme_service;
    private readonly IClock _clock;
    private readonly TimeSpan _search_debounce;
    private readonly List<RelayCommandBase> _commands = [];
    private readonly Dictionary<Guid, SpaceTreeItemDto> _space_index = new();
    private readonly PlanLayoutHistory _plan_history = new();
    private Guid? _search_highlight_space_id;
    private HashSet<Guid> _search_path_ids = [];
    private bool _is_search_dim_active;
    private int _search_dim_generation;
    private IReadOnlyDictionary<Guid, PlanSpaceBadge> _plan_badges = new Dictionary<Guid, PlanSpaceBadge>();
    private Guid? _focused_plan_space_id;

    private IReadOnlyList<SpaceTreeItemDto> _space_tree_data = [];
    private IReadOnlyList<SpaceDto> _plan_child_spaces = [];
    private IReadOnlyList<SpaceLayoutItemDto> _plan_layout = [];
    private Guid? _plan_view_space_id;
    private bool _is_scene_3d_mode;
    private IReadOnlyList<SpaceLayoutItemDto> _scene_3d_layout = [];
    private Guid? _scene_3d_viewed_space_id;
    private Guid? _scene_3d_selected_space_id;
    private Guid? _scene_3d_highlight_space_id;
    private IReadOnlyDictionary<Guid, int> _scene_3d_item_counts = new Dictionary<Guid, int>();
    private Guid? _content_space_id;
    private Guid? _content_parent_id;
    private string _content_space_name = string.Empty;
    private SpaceContentRowViewModel? _selected_content_row;
    private int _scene_3d_revision;
    private SpaceDto? _selected_space;
    private SpaceDto? _selected_detail_space;
    private int _selected_detail_space_child_count;
    private int _selected_detail_space_lot_count;
    private PlanSpaceViewModel? _selected_plan_space;
    private ItemDetailViewModel? _selected_item;
    private ItemLotRowViewModel? _selected_item_lot;
    private SpaceLotRowViewModel? _selected_space_lot;
    private SpaceOption? _move_target_space;
    private ImageSource? _item_photo;
    private string _search_text = string.Empty;
    private StatusFilterOption? _selected_status_filter;
    private bool _is_search_open;
    private bool _is_busy;
    private string _status_message = "Listo.";
    private string _toast_message = string.Empty;
    private bool _is_syncing_move_picker;
    private Guid? _last_item_category_id;
    private UnitOfMeasure? _last_item_unit;
    private string _quick_add_name = string.Empty;
    private string _quick_add_quantity_text = "1";
    private DateTime? _quick_add_expiry_date;
    private CategoryDto? _quick_add_category;
    private bool _is_toast_visible;
    private int _toast_generation;
    private int _unread_notification_count;
    private int _active_loan_count;
    private int _overdue_loan_count;
    private string _assistant_status = "Asistente: inactivo.";
    private string _space_filter_text = string.Empty;
    private double _plan_zoom = 1.0;
    private double _plan_rotation;
    private double _plan_origin_x = PlanLayoutCalculator.margin;
    private double _plan_origin_y = PlanLayoutCalculator.margin;
    private PlanToolKind _active_plan_tool = PlanToolKind.Select;
    private bool _has_door_preview;
    private double _door_preview_x1;
    private double _door_preview_y1;
    private double _door_preview_x2;
    private double _door_preview_y2;
    private bool _is_door_preview_valid;
    private bool _is_door_preview_removal;
    private string _door_placement_hint = string.Empty;
    private bool _has_door_invalid_area;
    private Geometry _door_invalid_area_geometry = Geometry.Empty;
    private bool _is_placing_door;
    private PlanWallOpeningEndpoint? _wall_opening_start;
    private bool _has_wall_opening_start;
    private double _wall_opening_start_marker_x;
    private double _wall_opening_start_marker_y;
    private PlanWallPoint? _wall_start;
    private bool _has_wall_preview;
    private double _wall_preview_x1;
    private double _wall_preview_y1;
    private double _wall_preview_x2;
    private double _wall_preview_y2;
    private double _wall_preview_thickness = 3;
    private double _wall_preview_label_x;
    private double _wall_preview_label_y;
    private string _wall_preview_length_label = string.Empty;
    private string _wall_preview_angle_label = string.Empty;
    private bool _is_wall_preview_valid;
    private string _wall_placement_hint = string.Empty;
    private bool _has_wall_start;
    private double _wall_start_marker_x;
    private double _wall_start_marker_y;
    private bool _is_placing_wall;
    private int _selected_plan_wall_index = -1;
    private IReadOnlyList<SpaceWallDto>? _wall_edit_original;
    private IReadOnlyList<SpaceWallDto>? _wall_edit_preview;
    private bool _wall_edit_is_start;
    private readonly List<PlanWallPoint> _wall_chain_points = [];
    private readonly List<(PlanWallPoint Start, PlanWallPoint End)> _wall_chain_segments = [];
    private bool _is_creating_room_from_walls;
    private SpaceShapeKind? _space_draft_shape;
    private bool _has_space_draft;
    private Point _space_draft_start;
    private Point _space_draft_current;
    private readonly List<Point> _space_draft_points = [];
    private Geometry _space_draft_geometry = Geometry.Empty;
    private bool _is_space_draft_valid;
    private string _space_draft_label = string.Empty;
    private double _space_draft_label_x;
    private double _space_draft_label_y;
    private string _space_draft_hint = string.Empty;
    private double _plan_canvas_width = 600;
    private double _plan_canvas_height = 400;
    private double _plan_grid_step_centimeters = 50;
    private double _plan_scale_bar_centimeters = 100;
    private double _plan_scale_bar_width = 40;
    private string _stock_quantity_text = "1";
    private DateTime? _new_lot_expiry_date;
    private CancellationTokenSource? _search_cancellation;
    private Task? _pending_search_task;
    private UserPreferencesDto? _preferences;
    private bool _is_initialized;

    public MainViewModel(
        IInventoryService inventory_service,
        IDialogService dialog_service,
        IThemeService theme_service,
        IClock? clock = null,
        TimeSpan? search_debounce = null)
    {
        _inventory_service = inventory_service ?? throw new ArgumentNullException(nameof(inventory_service));
        _dialog_service = dialog_service ?? throw new ArgumentNullException(nameof(dialog_service));
        _theme_service = theme_service ?? throw new ArgumentNullException(nameof(theme_service));
        _clock = clock ?? new SystemClock();
        _search_debounce = search_debounce ?? TimeSpan.FromMilliseconds(280);

        StatusFilters =
        [
            new StatusFilterOption("Todos", null),
            new StatusFilterOption("Stock bajo", ItemStatusFilter.LowStock),
            new StatusFilterOption("Sin stock", ItemStatusFilter.OutOfStock),
            new StatusFilterOption("Vence pronto", ItemStatusFilter.ExpiringSoon)
        ];
        _selected_status_filter = StatusFilters[0];

        Units = Enum.GetValues<UnitOfMeasure>()
            .Select(unit => new UnitOption(unit, DisplayText.ForUnit(unit)))
            .ToList();

        MovePicker.TargetChanged += OnMovePickerTargetChanged;
        PlanLayers.BadgesEnabled += (_, _) => _ = RefreshPlanBadgesAsync();
        RefreshCommand = Register(new AsyncRelayCommand(RefreshAsync, on_error: HandleCommandError));
        SearchCommand = Register(new AsyncRelayCommand(() => SearchAsync(), on_error: HandleCommandError));
        ClearSearchCommand = Register(new RelayCommand(ClearSearch));
        GoUpCommand = Register(new AsyncRelayCommand(GoUpAsync, () => SelectedSpace?.ParentId is not null, HandleCommandError));
        ContentGoUpCommand = Register(new AsyncRelayCommand(ContentGoUpAsync, () => CanContentGoUp, HandleCommandError));
        QuickAddCommand = Register(new AsyncRelayCommand(
            QuickAddAsync,
            () => CanQuickAdd && QuickAddName.Trim().Length > 0,
            HandleCommandError));
        AddItemCommand = Register(new AsyncRelayCommand(
            () => AddItemAsync(),
            () => StorableSpaces.Count > 0,
            HandleCommandError));
        EditItemCommand = Register(new AsyncRelayCommand(EditItemAsync, () => HasSelectedItem, HandleCommandError));
        DeleteItemCommand = Register(new AsyncRelayCommand(DeleteItemAsync, () => HasSelectedItem, HandleCommandError));
        AttachPhotoCommand = Register(new AsyncRelayCommand(AttachPhotoAsync, () => HasSelectedItem, HandleCommandError));
        AddStockCommand = Register(new AsyncRelayCommand(AddStockAsync, () => HasSelectedItem, HandleCommandError));
        RemoveStockCommand = Register(new AsyncRelayCommand(RemoveStockAsync, () => SelectedItemLot is not null, HandleCommandError));
        AdjustStockCommand = Register(new AsyncRelayCommand(AdjustStockAsync, () => SelectedItemLot is not null, HandleCommandError));
        RemoveOneFromLotCommand = Register(new AsyncRelayCommand<ILotRowViewModel>(
            RemoveOneFromLotAsync,
            lot => lot.Quantity > 0,
            HandleCommandError));
        DeleteLotCommand = Register(new AsyncRelayCommand<ILotRowViewModel>(
            DeleteLotAsync,
            on_error: HandleCommandError));
        MoveItemCommand = Register(new AsyncRelayCommand(
            MoveItemAsync,
            () => HasSelectedItem && MoveTargetSpace is not null
                && SelectedItem!.Detail.StockLots.Any(lot =>
                    lot.Status == "Active" && lot.SpaceId != MoveTargetSpace.Id),
            HandleCommandError));
        AddSpaceCommand = Register(new AsyncRelayCommand(AddSpaceAsync, on_error: HandleCommandError));
        AddDetailSpaceCommand = Register(new AsyncRelayCommand(
            AddDetailSpaceAsync,
            () => SelectedDetailSpace is { } space
                && SpaceOptionsBuilder.GetAllowedChildTypes(space.Type).Count > 0,
            HandleCommandError));
        AddDetailItemCommand = Register(new AsyncRelayCommand(
            AddDetailItemAsync,
            () => SelectedDetailSpace is { } space && SpaceOptionsBuilder.IsStorable(space.Type),
            HandleCommandError));
        EditSpaceCommand = Register(new AsyncRelayCommand(
            () => EditSpaceAsync(),
            () => SelectedSpace is not null,
            HandleCommandError));
        DeleteSpaceCommand = Register(new AsyncRelayCommand(
            () => DeleteSpaceAsync(),
            () => SelectedSpace is { ParentId: not null },
            HandleCommandError));
        EditDetailSpaceCommand = Register(new AsyncRelayCommand(
            EditDetailSpaceAsync,
            () => SelectedDetailSpace is not null,
            HandleCommandError));
        DeleteDetailSpaceCommand = Register(new AsyncRelayCommand(
            DeleteDetailSpaceAsync,
            () => SelectedDetailSpace is { ParentId: not null },
            HandleCommandError));
        DeleteSelectedPlanWallCommand = Register(new AsyncRelayCommand(
            DeleteSelectedPlanWallAsync,
            () => HasSelectedPlanWall,
            HandleCommandError));
        OpenSpaceLotItemCommand = Register(new AsyncRelayCommand(
            OpenSpaceLotItemAsync,
            () => SelectedSpaceLot is not null,
            HandleCommandError));
        NavigateBreadcrumbCommand = Register(new AsyncRelayCommand<BreadcrumbItem>(
            breadcrumb => SelectSpaceByIdInternalAsync(breadcrumb.Id, preserve_item: false),
            on_error: HandleCommandError));
        OpenPlanSpaceCommand = Register(new AsyncRelayCommand<PlanSpaceViewModel>(
            FocusPlanSpaceAsync,
            on_error: HandleCommandError));
        ToggleThemeCommand = Register(new AsyncRelayCommand(ToggleThemeAsync, on_error: HandleCommandError));
        OpenPreferencesCommand = Register(new AsyncRelayCommand(OpenPreferencesAsync, on_error: HandleCommandError, allow_concurrent_executions: true));
        OpenLoansCommand = Register(new AsyncRelayCommand(OpenLoansAsync, on_error: HandleCommandError, allow_concurrent_executions: true));
        OpenNotificationsCommand = Register(new AsyncRelayCommand(
            OpenNotificationsAsync,
            on_error: HandleCommandError,
            allow_concurrent_executions: true));
        OpenScene3DCommand = Register(new AsyncRelayCommand(ShowScene3DAsync, on_error: HandleCommandError));
        ShowPlan2DCommand = Register(new RelayCommand(ShowPlan2D));
        ChangePasswordCommand = Register(new RelayCommand(ChangePassword));
        OpenSecurityCommand = Register(new RelayCommand(OpenSecurity));
        OpenAuditCommand = Register(new AsyncRelayCommand(
            () => _dialog_service.ShowAuditPanelAsync(),
            on_error: HandleCommandError,
            allow_concurrent_executions: true));
        OpenItemsCommand = Register(new AsyncRelayCommand(
            OpenItemsAsync,
            on_error: HandleCommandError,
            allow_concurrent_executions: true));
        ZoomInCommand = Register(new RelayCommand(() => PlanZoom *= 1.15));
        ZoomOutCommand = Register(new RelayCommand(() => PlanZoom /= 1.15));
        RotatePlanLeftCommand = Register(new RelayCommand(
            () => RotatePlan(-plan_rotation_step_degrees)));
        RotatePlanRightCommand = Register(new RelayCommand(
            () => RotatePlan(plan_rotation_step_degrees)));
        ResetZoomCommand = Register(new RelayCommand(ResetPlanView));
        ActivatePlanToolCommand = Register(new RelayCommand<string>(ActivatePlanTool));
        UndoPlanCommand = Register(new AsyncRelayCommand(
            UndoPlanAsync,
            () => _plan_history.CanUndo,
            HandleCommandError));
        RedoPlanCommand = Register(new AsyncRelayCommand(
            RedoPlanAsync,
            () => _plan_history.CanRedo,
            HandleCommandError));
    }

    public ObservableCollection<SpaceNodeViewModel> SpaceTree { get; } = [];

    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = [];

    public ObservableCollection<PlanSpaceViewModel> PlanSpaces { get; } = [];

    public ObservableCollection<PlanGridLine> PlanMinorGridLines { get; } = [];

    public ObservableCollection<PlanGridLine> PlanMajorGridLines { get; } = [];

    /// <summary>Paredes del espacio visto, ya convertidas a píxeles del plano.</summary>
    public ObservableCollection<PlanWallLine> PlanWalls { get; } = [];

    public ObservableCollection<PlanWallHandle> PlanWallHandles { get; } = [];

    /// <summary>Hojas de las puertas del espacio visto en el plano 2D.</summary>
    public ObservableCollection<PlanDoorLeaf> PlanDoors { get; } = [];

    public ObservableCollection<SearchResultDto> SearchResults { get; } = [];

    public ObservableCollection<SpaceLotRowViewModel> SpaceLots { get; } = [];

    public ObservableCollection<SpaceLotRowViewModel> DetailSpaceLots { get; } = [];

    /// <summary>Contenido plano del espacio seleccionado en el plano o en 3D.</summary>
    public ObservableCollection<SpaceContentRowViewModel> ContentRows { get; } = [];

    public ObservableCollection<CategoryDto> Categories { get; } = [];

    public ObservableCollection<SpaceOption> StorableSpaces { get; } = [];

    public IReadOnlyList<StatusFilterOption> StatusFilters { get; }

    public IReadOnlyList<UnitOption> Units { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand SearchCommand { get; }

    public RelayCommand ClearSearchCommand { get; }

    public AsyncRelayCommand GoUpCommand { get; }

    /// <summary>Flecha sobre la tabla: vuelve al espacio que contiene al que se está viendo.</summary>
    public AsyncRelayCommand ContentGoUpCommand { get; }

    /// <summary>
    /// Carga rápida en la tabla de contenido (T-12.11): nombre, cantidad y
    /// vencimiento opcional; Enter guarda y deja el campo listo para el siguiente.
    /// </summary>
    public AsyncRelayCommand QuickAddCommand { get; }

    /// <summary>Se guardó desde la carga rápida: la vista vuelve el foco al nombre.</summary>
    public event EventHandler? QuickAddCompleted;

    public string QuickAddName
    {
        get => _quick_add_name;
        set
        {
            if (SetProperty(ref _quick_add_name, value ?? string.Empty))
            {
                QuickAddCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string QuickAddQuantityText
    {
        get => _quick_add_quantity_text;
        set => SetProperty(ref _quick_add_quantity_text, value ?? string.Empty);
    }

    public DateTime? QuickAddExpiryDate
    {
        get => _quick_add_expiry_date;
        set => SetProperty(ref _quick_add_expiry_date, value);
    }

    /// <summary>Categoría de la carga rápida; arranca en la última usada.</summary>
    public CategoryDto? QuickAddCategory
    {
        get => _quick_add_category;
        set => SetProperty(ref _quick_add_category, value);
    }

    /// <summary>La tabla muestra un espacio donde se pueden guardar artículos.</summary>
    public bool CanQuickAdd => _content_space_id is Guid space_id
        && StorableSpaces.Any(space => space.Id == space_id);

    public string QuickAddHint => string.IsNullOrWhiteSpace(_content_space_name)
        ? "Agregar artículo"
        : $"Agregar a «{_content_space_name}»";

    public async Task QuickAddAsync()
    {
        if (_content_space_id is not Guid space_id || !CanQuickAdd)
        {
            StatusMessage = "Elige un espacio donde guardar artículos.";
            return;
        }

        var name = QuickAddName.Trim();
        if (name.Length == 0)
        {
            return;
        }

        if (!decimal.TryParse(QuickAddQuantityText, NumberStyles.Number, CultureInfo.CurrentCulture, out var quantity)
            && !decimal.TryParse(QuickAddQuantityText, NumberStyles.Number, CultureInfo.InvariantCulture, out quantity))
        {
            quantity = 0;
        }

        if (quantity <= 0)
        {
            _dialog_service.ShowError("La cantidad debe ser un número mayor que cero.");
            return;
        }

        var category = QuickAddCategory
            ?? Categories.FirstOrDefault(candidate => candidate.Id == _last_item_category_id)
            ?? Categories.FirstOrDefault();
        if (category is null)
        {
            _dialog_service.ShowError("No hay categorías disponibles.");
            return;
        }

        var known_items = await LoadKnownItemsAsync();
        var editor_result = new ItemEditorResult(
            category.Id,
            name,
            string.Empty,
            _last_item_unit ?? _preferences?.DefaultUnit ?? UnitOfMeasure.Unit,
            0,
            space_id,
            quantity,
            QuickAddExpiryDate is DateTime expiry ? DateOnly.FromDateTime(expiry) : null,
            null,
            null);
        if (!await SaveNewItemAsync(editor_result, known_items))
        {
            return;
        }

        _last_item_category_id = category.Id;
        QuickAddName = string.Empty;
        QuickAddQuantityText = "1";
        QuickAddExpiryDate = null;
        await RefreshContentRowsAsync(space_id);
        if (SelectedSpace?.Id == space_id)
        {
            await SelectSpaceByIdInternalAsync(space_id, preserve_item: false);
        }

        StatusMessage = $"«{name}» guardado.";
        QuickAddCompleted?.Invoke(this, EventArgs.Empty);
    }


    public AsyncRelayCommand AddItemCommand { get; }

    public AsyncRelayCommand EditItemCommand { get; }

    public AsyncRelayCommand DeleteItemCommand { get; }

    public AsyncRelayCommand AttachPhotoCommand { get; }

    public AsyncRelayCommand AddStockCommand { get; }

    public AsyncRelayCommand RemoveStockCommand { get; }

    /// <summary>Quita una unidad del lote de la fila (botón «−1»).</summary>
    public AsyncRelayCommand<ILotRowViewModel> RemoveOneFromLotCommand { get; }

    /// <summary>Elimina el lote de la fila completo, previa confirmación.</summary>
    public AsyncRelayCommand<ILotRowViewModel> DeleteLotCommand { get; }

    public AsyncRelayCommand AdjustStockCommand { get; }

    public AsyncRelayCommand MoveItemCommand { get; }

    public AsyncRelayCommand AddSpaceCommand { get; }

    public AsyncRelayCommand AddDetailSpaceCommand { get; }

    public AsyncRelayCommand AddDetailItemCommand { get; }

    public AsyncRelayCommand EditSpaceCommand { get; }

    public AsyncRelayCommand DeleteSpaceCommand { get; }

    public AsyncRelayCommand EditDetailSpaceCommand { get; }

    public AsyncRelayCommand DeleteDetailSpaceCommand { get; }

    public AsyncRelayCommand DeleteSelectedPlanWallCommand { get; }

    public AsyncRelayCommand OpenSpaceLotItemCommand { get; }

    public AsyncRelayCommand<BreadcrumbItem> NavigateBreadcrumbCommand { get; }

    public AsyncRelayCommand<PlanSpaceViewModel> OpenPlanSpaceCommand { get; }

    public AsyncRelayCommand ToggleThemeCommand { get; }

    public AsyncRelayCommand OpenPreferencesCommand { get; }

    public AsyncRelayCommand OpenLoansCommand { get; }

    public AsyncRelayCommand OpenNotificationsCommand { get; }

    public AsyncRelayCommand OpenScene3DCommand { get; }

    /// <summary>Vuelve al plano 2D desde la vista 3D del área central.</summary>
    public RelayCommand ShowPlan2DCommand { get; }

    public RelayCommand ChangePasswordCommand { get; }

    public RelayCommand OpenSecurityCommand { get; }

    /// <summary>Abre o cierra el panel de auditoría (solo administradores).</summary>
    public AsyncRelayCommand OpenAuditCommand { get; }

    /// <summary>Abre o cierra el panel con todos los artículos del hogar.</summary>
    public AsyncRelayCommand OpenItemsCommand { get; }

    /// <summary>La cuenta solo consulta: la barra lo indica y las escrituras se rechazan.</summary>
    public bool IsReadOnlyAccount => _inventory_service.CurrentRole == UserRole.ReadOnly;

    /// <summary>Solo los administradores ven «Seguridad y respaldo».</summary>
    public bool CanManageSecurity => RolePolicy.CanManageHousehold(_inventory_service.CurrentRole);

    public RelayCommand ZoomInCommand { get; }

    public RelayCommand ZoomOutCommand { get; }

    public RelayCommand ResetZoomCommand { get; }

    /// <summary>Gira todo el plano 2D en pasos de 15°.</summary>
    public RelayCommand RotatePlanLeftCommand { get; }

    /// <summary>Gira todo el plano 2D en pasos de 15° en el otro sentido.</summary>
    public RelayCommand RotatePlanRightCommand { get; }

    /// <summary>Selección de la herramienta activa en la paleta del plano 2D.</summary>
    public RelayCommand<string> ActivatePlanToolCommand { get; }

    /// <summary>Deshace el último cambio de diseño del plano.</summary>
    public AsyncRelayCommand UndoPlanCommand { get; }

    /// <summary>Rehace el último cambio deshecho del plano.</summary>
    public AsyncRelayCommand RedoPlanCommand { get; }

    /// <summary>Descripción del botón deshacer: nombra el cambio, venga del plano 2D o del editor 3D.</summary>
    public string UndoPlanToolTip =>
        PlanHistoryText.ToolTip("Deshacer", _plan_history.UndoDescription, "Ctrl+Z");

    /// <summary>Descripción del botón rehacer con el cambio que se volvería a aplicar.</summary>
    public string RedoPlanToolTip =>
        PlanHistoryText.ToolTip("Rehacer", _plan_history.RedoDescription, "Ctrl+Y");

    public Task? PendingSearchTask => _pending_search_task;

    public SpaceDto? SelectedSpace
    {
        get => _selected_space;
        private set
        {
            if (!SetProperty(ref _selected_space, value))
            {
                return;
            }

            OnPropertyChanged(nameof(PlanLevelLabel));
            OnPropertyChanged(nameof(HasPlanLevel));
            RaiseSpaceDetailProperties();
            RefreshCommandStates();
        }
    }

    public SpaceDto? SelectedDetailSpace
    {
        get => _selected_detail_space;
        private set
        {
            if (SetProperty(ref _selected_detail_space, value))
            {
                RaiseSpaceDetailProperties();
                RefreshCommandStates();
            }
        }
    }

    public PlanSpaceViewModel? SelectedPlanSpace
    {
        get => _selected_plan_space;
        private set
        {
            if (ReferenceEquals(_selected_plan_space, value))
            {
                return;
            }

            if (value is null && _selected_plan_space is not null)
            {
                _selected_plan_space.IsSelected = false;
            }

            _selected_plan_space = value;
            UpdatePlanPickability();

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedPlanSpace));
            OnPropertyChanged(nameof(ShowSelectedSpaceDetails));
        }
    }

    public ItemDetailViewModel? SelectedItem
    {
        get => _selected_item;
        private set
        {
            if (!SetProperty(ref _selected_item, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasSelectedItem));
            OnPropertyChanged(nameof(HasSelectedSpace));
            OnPropertyChanged(nameof(IsDetailEmpty));
            OnPropertyChanged(nameof(ShowSelectedSpaceDetails));
            RefreshCommandStates();
        }
    }

    public ItemLotRowViewModel? SelectedItemLot
    {
        get => _selected_item_lot;
        set
        {
            if (SetProperty(ref _selected_item_lot, value))
            {
                RefreshCommandStates();
            }
        }
    }

    public SpaceLotRowViewModel? SelectedSpaceLot
    {
        get => _selected_space_lot;
        set
        {
            if (SetProperty(ref _selected_space_lot, value))
            {
                RefreshCommandStates();
            }
        }
    }

    public SpaceContentRowViewModel? SelectedContentRow
    {
        get => _selected_content_row;
        private set => SetProperty(ref _selected_content_row, value);
    }

    public string ContentTableTitle => string.IsNullOrWhiteSpace(_content_space_name)
        ? "CONTENIDO"
        : $"CONTENIDO DE «{_content_space_name}»";

    public string ContentTableSummary => $"{ContentRows.Count} elemento(s)";

    public bool HasContentRows => ContentRows.Count > 0;

    public string ContentTableEmptyMessage =>
        "Este espacio no tiene elementos. Arrastra un artículo aquí para moverlo.";

    /// <summary>Selector por niveles de «Mover a otro espacio».</summary>
    public MoveDestinationPicker MovePicker { get; } = new();

    public SpaceOption? MoveTargetSpace
    {
        get => _move_target_space;
        set
        {
            if (SetProperty(ref _move_target_space, value))
            {
                if (!_is_syncing_move_picker)
                {
                    MovePicker.Show(value?.Id);
                }

                RefreshCommandStates();
            }
        }
    }

    public ImageSource? ItemPhoto
    {
        get => _item_photo;
        private set
        {
            if (SetProperty(ref _item_photo, value))
            {
                OnPropertyChanged(nameof(HasItemPhoto));
            }
        }
    }

    public string SearchText
    {
        get => _search_text;
        set
        {
            if (!SetProperty(ref _search_text, value))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                ClearSearch();
                OnPropertyChanged(nameof(IsSearchTextEmpty));
                return;
            }

            OnPropertyChanged(nameof(IsSearchTextEmpty));
            ScheduleSearch();
        }
    }

    public StatusFilterOption? SelectedStatusFilter
    {
        get => _selected_status_filter;
        set
        {
            if (!SetProperty(ref _selected_status_filter, value ?? StatusFilters[0]))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                ScheduleSearch();
            }
        }
    }

    public bool IsSearchOpen
    {
        get => _is_search_open;
        private set => SetProperty(ref _is_search_open, value);
    }

    public bool IsBusy
    {
        get => _is_busy;
        private set => SetProperty(ref _is_busy, value);
    }

    public string StatusMessage
    {
        get => _status_message;
        private set => SetProperty(ref _status_message, value);
    }

    /// <summary>Texto del aviso breve que confirma una acción sin abrir ventanas.</summary>
    public string ToastMessage
    {
        get => _toast_message;
        private set => SetProperty(ref _toast_message, value);
    }

    public bool IsToastVisible
    {
        get => _is_toast_visible;
        private set => SetProperty(ref _is_toast_visible, value);
    }

    /// <summary>Tiempo que queda visible el aviso breve.</summary>
    public static TimeSpan ToastDuration { get; } = TimeSpan.FromSeconds(3.5);

    /// <summary>
    /// Muestra un aviso breve que se oculta solo. Si llega otro antes de que
    /// se oculte, el nuevo reemplaza al anterior y reinicia el tiempo.
    /// </summary>
    public async Task ShowToastAsync(string message)
    {
        var generation = ++_toast_generation;
        ToastMessage = message;
        IsToastVisible = true;
        await Task.Delay(ToastDuration);
        if (generation == _toast_generation)
        {
            IsToastVisible = false;
        }
    }

    /// <summary>Cantidad de avisos sin leer que muestra la campana.</summary>
    public int UnreadNotificationCount
    {
        get => _unread_notification_count;
        private set
        {
            if (SetProperty(ref _unread_notification_count, value))
            {
                OnPropertyChanged(nameof(HasUnreadNotifications));
                OnPropertyChanged(nameof(NotificationBadgeText));
            }
        }
    }

    public bool HasUnreadNotifications => UnreadNotificationCount > 0;

    public string NotificationBadgeText => UnreadNotificationCount > 99
        ? "99+"
        : UnreadNotificationCount.ToString(CultureInfo.CurrentCulture);

    /// <summary>Préstamos sin devolver: se muestran en el botón «Préstamos».</summary>
    public int ActiveLoanCount
    {
        get => _active_loan_count;
        private set
        {
            if (SetProperty(ref _active_loan_count, value))
            {
                OnPropertyChanged(nameof(HasActiveLoans));
                OnPropertyChanged(nameof(LoansToolTip));
            }
        }
    }

    public int OverdueLoanCount
    {
        get => _overdue_loan_count;
        private set
        {
            if (SetProperty(ref _overdue_loan_count, value))
            {
                OnPropertyChanged(nameof(HasOverdueLoans));
                OnPropertyChanged(nameof(LoansToolTip));
            }
        }
    }

    public bool HasActiveLoans => ActiveLoanCount > 0;

    public bool HasOverdueLoans => OverdueLoanCount > 0;

    public string LoansToolTip => ActiveLoanCount == 0
        ? "Préstamos: no hay nada prestado"
        : OverdueLoanCount > 0
            ? $"Préstamos: {ActiveLoanCount} sin devolver, {OverdueLoanCount} vencido(s)"
            : $"Préstamos: {ActiveLoanCount} sin devolver";

    public string SpaceFilterText
    {
        get => _space_filter_text;
        set
        {
            if (SetProperty(ref _space_filter_text, value))
            {
                OnPropertyChanged(nameof(IsSpaceFilterEmpty));
                ApplySpaceFilter();
            }
        }
    }

    public double PlanZoom
    {
        get => _plan_zoom;
        set
        {
            var clamped_value = Math.Clamp(
                value,
                PlanViewportCalculator.minimum_zoom,
                PlanViewportCalculator.maximum_zoom);
            if (!SetProperty(ref _plan_zoom, clamped_value))
            {
                return;
            }

            ApplyPlanScale();
            OnPropertyChanged(nameof(PlanZoomLabel));
        }
    }

    public string PlanZoomLabel => $"{Math.Round(PlanZoom * 100)} %";

    /// <summary>
    /// Giro de toda la vista del plano en grados. No altera la orientación de
    /// los espacios guardados: solo cambia cómo se muestra el conjunto.
    /// </summary>
    public double PlanRotation
    {
        get => _plan_rotation;
        private set
        {
            if (!SetProperty(ref _plan_rotation, NormalizePlanRotation(value)))
            {
                return;
            }

            OnPropertyChanged(nameof(PlanRotationLabel));
        }
    }

    public string PlanRotationLabel => $"{Math.Round(PlanRotation)}°";

    /// <summary>
    /// Origen en píxeles del contenido del plano. Crece con la rotación para
    /// que ninguna figura girada quede recortada en los bordes.
    /// </summary>
    public double PlanOriginX => _plan_origin_x;

    public double PlanOriginY => _plan_origin_y;

    public PlanToolKind ActivePlanTool
    {
        get => _active_plan_tool;
        set
        {
            if (!SetProperty(ref _active_plan_tool, value))
            {
                return;
            }

            OnPropertyChanged(nameof(IsSelectToolActive));
            OnPropertyChanged(nameof(IsRectangleToolActive));
            OnPropertyChanged(nameof(IsEllipseToolActive));
            OnPropertyChanged(nameof(IsPolygonToolActive));
            OnPropertyChanged(nameof(IsDoorToolActive));
            OnPropertyChanged(nameof(IsOpeningToolActive));
            OnPropertyChanged(nameof(IsOpeningOrDoorToolActive));
            OnPropertyChanged(nameof(IsWallToolActive));
            OnPropertyChanged(nameof(PlanToolHint));
            OnPropertyChanged(nameof(PlanToolWarning));
            OnPropertyChanged(nameof(HasPlanToolWarning));
            UpdateDoorToolMode(value);
            UpdateWallToolMode(value);
            UpdateWallOpeningToolMode(value);
            UpdateSpaceToolMode(value);
        }
    }

    public bool IsSelectToolActive => ActivePlanTool == PlanToolKind.Select;

    public bool IsRectangleToolActive => ActivePlanTool == PlanToolKind.Rectangle;

    public bool IsEllipseToolActive => ActivePlanTool == PlanToolKind.Ellipse;

    public bool IsPolygonToolActive => ActivePlanTool == PlanToolKind.Polygon;

    public bool IsDoorToolActive => ActivePlanTool == PlanToolKind.Door;

    public bool IsOpeningToolActive => ActivePlanTool == PlanToolKind.Opening;

    public bool IsOpeningOrDoorToolActive =>
        IsDoorToolActive || IsOpeningToolActive;

    public bool IsWallToolActive => ActivePlanTool == PlanToolKind.Wall;

    public string PlanToolHint => !string.IsNullOrEmpty(_space_draft_hint)
        ? _space_draft_hint
        : ActivePlanTool switch
        {
            PlanToolKind.Rectangle => "Arrastra en el plano para definir el tamaño del rectángulo.",
            PlanToolKind.Ellipse => "Arrastra en el plano para definir el tamaño del óvalo.",
            PlanToolKind.Polygon => "Haz clic para agregar vértices del polígono; doble clic o clic en el primero para cerrar.",
            PlanToolKind.Door => "Haz clic en el borde para colocar una puerta o sobre una puerta existente para quitarla. Las zonas rojas no son válidas; Ctrl+Z deshace.",
            PlanToolKind.Opening => "Haz dos clics sobre una misma pared para marcar el inicio y el final de una abertura de 210 cm de alto. Ctrl+Z deshace.",
            PlanToolKind.Wall => "Haz clic en el inicio y luego en el final; el dibujo continúa desde el último extremo. Los extremos y paredes cercanas se unen solos; Esc o Seleccionar cancela.",
            _ => "Selecciona y arrastra. Selecciona una pared para mover sus extremos; Supr la elimina. Edita el espacio para cambiar el color del grupo. WASD desplaza, Q/E gira la vista y F encuadra.",
        };

    /// <summary>
    /// Aviso del borrador de espacio («demasiado pequeño»…). La instrucción
    /// que se carga al elegir una forma no cuenta: la explica la descripción emergente.
    /// </summary>
    public string PlanToolWarning =>
        string.IsNullOrEmpty(_space_draft_hint)
        || (ActivePlanTool.TryGetShapeKind(out var shape_kind) && _space_draft_hint == GetShapeToolHint(shape_kind))
            ? string.Empty
            : _space_draft_hint;

    public bool HasPlanToolWarning => !string.IsNullOrEmpty(PlanToolWarning);

    public bool HasSelectedPlanWall => _selected_plan_wall_index >= 0;

    /// <summary>Indica si hay una línea de vista previa de puerta visible.</summary>
    public bool HasDoorPreview
    {
        get => _has_door_preview;
        private set => SetProperty(ref _has_door_preview, value);
    }

    public double DoorPreviewX1
    {
        get => _door_preview_x1;
        private set => SetProperty(ref _door_preview_x1, value);
    }

    public double DoorPreviewY1
    {
        get => _door_preview_y1;
        private set => SetProperty(ref _door_preview_y1, value);
    }

    public double DoorPreviewX2
    {
        get => _door_preview_x2;
        private set => SetProperty(ref _door_preview_x2, value);
    }

    public double DoorPreviewY2
    {
        get => _door_preview_y2;
        private set => SetProperty(ref _door_preview_y2, value);
    }

    public bool HasWallOpeningStart
    {
        get => _has_wall_opening_start;
        private set => SetProperty(ref _has_wall_opening_start, value);
    }

    public double WallOpeningStartMarkerX
    {
        get => _wall_opening_start_marker_x;
        private set => SetProperty(ref _wall_opening_start_marker_x, value);
    }

    public double WallOpeningStartMarkerY
    {
        get => _wall_opening_start_marker_y;
        private set => SetProperty(ref _wall_opening_start_marker_y, value);
    }

    /// <summary>Color de la vista previa: verde en el borde válido, rojo si no.</summary>
    public bool IsDoorPreviewValid
    {
        get => _is_door_preview_valid;
        private set => SetProperty(ref _is_door_preview_valid, value);
    }

    /// <summary>Indica que la vista previa apunta a una puerta que se eliminará.</summary>
    public bool IsDoorPreviewRemoval
    {
        get => _is_door_preview_removal;
        private set => SetProperty(ref _is_door_preview_removal, value);
    }

    /// <summary>Mensaje que explica dónde se puede colocar la puerta.</summary>
    public string DoorPlacementHint
    {
        get => _door_placement_hint;
        private set => SetProperty(ref _door_placement_hint, value);
    }

    /// <summary>
    /// Indica si el espacio visto tiene un borde visible que se debe marcar
    /// como zona no válida por dentro.
    /// </summary>
    public bool HasDoorInvalidArea
    {
        get => _has_door_invalid_area;
        private set => SetProperty(ref _has_door_invalid_area, value);
    }

    public Geometry DoorInvalidAreaGeometry
    {
        get => _door_invalid_area_geometry;
        private set => SetProperty(ref _door_invalid_area_geometry, value);
    }

    /// <summary>Indica si hay una línea de vista previa de pared visible.</summary>
    public bool HasWallPreview
    {
        get => _has_wall_preview;
        private set => SetProperty(ref _has_wall_preview, value);
    }

    public double WallPreviewX1
    {
        get => _wall_preview_x1;
        private set => SetProperty(ref _wall_preview_x1, value);
    }

    public double WallPreviewY1
    {
        get => _wall_preview_y1;
        private set => SetProperty(ref _wall_preview_y1, value);
    }

    public double WallPreviewX2
    {
        get => _wall_preview_x2;
        private set => SetProperty(ref _wall_preview_x2, value);
    }

    public double WallPreviewY2
    {
        get => _wall_preview_y2;
        private set => SetProperty(ref _wall_preview_y2, value);
    }

    public double WallPreviewThickness
    {
        get => _wall_preview_thickness;
        private set => SetProperty(ref _wall_preview_thickness, value);
    }

    public double WallPreviewLabelX
    {
        get => _wall_preview_label_x;
        private set => SetProperty(ref _wall_preview_label_x, value);
    }

    public double WallPreviewLabelY
    {
        get => _wall_preview_label_y;
        private set => SetProperty(ref _wall_preview_label_y, value);
    }

    public string WallPreviewLengthLabel
    {
        get => _wall_preview_length_label;
        private set => SetProperty(ref _wall_preview_length_label, value);
    }

    public string WallPreviewAngleLabel
    {
        get => _wall_preview_angle_label;
        private set => SetProperty(ref _wall_preview_angle_label, value);
    }

    /// <summary>Color de la vista previa: verde si la pared es válida, rojo si no.</summary>
    public bool IsWallPreviewValid
    {
        get => _is_wall_preview_valid;
        private set => SetProperty(ref _is_wall_preview_valid, value);
    }

    /// <summary>Mensaje que explica cómo completar o corregir la pared.</summary>
    public string WallPlacementHint
    {
        get => _wall_placement_hint;
        private set => SetProperty(ref _wall_placement_hint, value);
    }

    /// <summary>Indica que el primer clic ya fijó el inicio de la pared.</summary>
    public bool HasWallStart
    {
        get => _has_wall_start;
        private set => SetProperty(ref _has_wall_start, value);
    }

    public double WallStartMarkerX
    {
        get => _wall_start_marker_x;
        private set => SetProperty(ref _wall_start_marker_x, value);
    }

    public double WallStartMarkerY
    {
        get => _wall_start_marker_y;
        private set => SetProperty(ref _wall_start_marker_y, value);
    }

    /// <summary>Indica que hay un espacio en borrador sobre el plano.</summary>
    public bool HasSpaceDraft
    {
        get => _has_space_draft;
        private set => SetProperty(ref _has_space_draft, value);
    }

    /// <summary>Figura de vista previa del espacio que se está dibujando.</summary>
    public Geometry SpaceDraftGeometry
    {
        get => _space_draft_geometry;
        private set => SetProperty(ref _space_draft_geometry, value);
    }

    public bool IsSpaceDraftValid
    {
        get => _is_space_draft_valid;
        private set => SetProperty(ref _is_space_draft_valid, value);
    }

    public string SpaceDraftLabel
    {
        get => _space_draft_label;
        private set => SetProperty(ref _space_draft_label, value);
    }

    public double SpaceDraftLabelX
    {
        get => _space_draft_label_x;
        private set => SetProperty(ref _space_draft_label_x, value);
    }

    public double SpaceDraftLabelY
    {
        get => _space_draft_label_y;
        private set => SetProperty(ref _space_draft_label_y, value);
    }

    public string SpaceDraftHint
    {
        get => _space_draft_hint;
        private set
        {
            if (SetProperty(ref _space_draft_hint, value))
            {
                OnPropertyChanged(nameof(PlanToolHint));
                OnPropertyChanged(nameof(PlanToolWarning));
                OnPropertyChanged(nameof(HasPlanToolWarning));
            }
        }
    }

    /// <summary>Píxeles por centímetro con el zoom actual.</summary>
    public double PlanPixelScale => PlanScale;

    /// <summary>Paso de la cuadrícula visible, usado por los imanes del arrastre.</summary>
    public double PlanGridStepCentimeters => _plan_grid_step_centimeters;

    public string PlanGridLabel =>
        $"Cuadrícula cada {_plan_grid_step_centimeters.ToString("0", CultureInfo.CurrentCulture)} cm";

    public string PlanScaleBarLabel =>
        _plan_scale_bar_centimeters >= 100
            ? $"{(_plan_scale_bar_centimeters / 100).ToString("0.##", CultureInfo.CurrentCulture)} m"
            : $"{_plan_scale_bar_centimeters.ToString("0", CultureInfo.CurrentCulture)} cm";

    public double PlanScaleBarWidth => _plan_scale_bar_width;

    public double PlanCanvasWidth
    {
        get => _plan_canvas_width;
        private set => SetProperty(ref _plan_canvas_width, value);
    }

    public double PlanCanvasHeight
    {
        get => _plan_canvas_height;
        private set => SetProperty(ref _plan_canvas_height, value);
    }

    public string StockQuantityText
    {
        get => _stock_quantity_text;
        set => SetProperty(ref _stock_quantity_text, value);
    }

    public DateTime? NewLotExpiryDate
    {
        get => _new_lot_expiry_date;
        set => SetProperty(ref _new_lot_expiry_date, value);
    }

    public string ThemeButtonText => _theme_service.IsDark ? "☀ Tema claro" : "🌙 Tema oscuro";

    /// <summary>Indica si el tema activo es oscuro; la barra superior muestra el sol o la luna.</summary>
    public bool IsDarkTheme => _theme_service.IsDark;

    public bool HasSelectedItem => SelectedItem is not null;

    public bool HasSelectedSpace =>
        SelectedDetailSpace is not null && SelectedItem is null && !HasSelectedPlanWall;

    public bool ShowSelectedSpaceDetails => HasSelectedSpace;

    public bool IsDetailEmpty => !HasSelectedItem && !HasSelectedSpace && !HasSelectedPlanWall;

    public bool HasPlanSpaces => PlanSpaces.Count > 0;

    public bool HasSelectedPlanSpace => SelectedPlanSpace is not null;

    public SpaceWallDto? SelectedPlanWall =>
        _selected_plan_wall_index >= 0
        && _selected_plan_wall_index < GetViewedWalls().Count
            ? GetViewedWalls()[_selected_plan_wall_index]
            : null;

    public string SelectedPlanWallTitle => SelectedPlanWall is null
        ? string.Empty
        : $"Pared {_selected_plan_wall_index + 1}";

    public string SelectedPlanWallSummary => SelectedPlanWall is not { } wall
        ? string.Empty
        : $"{SpaceOpeningGeometry.Length(wall):0.#} cm de largo · "
            + $"{wall.Height:0.#} cm de alto · {wall.Thickness:0.#} cm de grosor";

    public string SelectedPlanWallOpenings =>
        SelectedPlanWall is not { } wall
            ? string.Empty
            : $"{wall.Doors.Count} puerta(s) o abertura(s)";

    public bool HasSpaceLots => SpaceLots.Count > 0;

    public bool IsSpaceTreeEmpty => SpaceTree.Count == 0;

    public bool IsSearchTextEmpty => string.IsNullOrWhiteSpace(SearchText);

    public bool IsSpaceFilterEmpty => string.IsNullOrWhiteSpace(SpaceFilterText);

    public bool HasItemPhoto => ItemPhoto is not null;

    public bool HasSearchResults => SearchResults.Count > 0;

    public string SpaceCountLabel => $"{_space_index.Count} espacio(s)";

    public string SelectedSpaceTitle => SelectedDetailSpace?.Name ?? "Sin espacio seleccionado";

    public string SelectedSpaceTypeLabel =>
        SelectedDetailSpace is null ? string.Empty : DisplayText.ForSpaceType(SelectedDetailSpace.Type);

    public string SelectedSpaceDescription =>
        string.IsNullOrWhiteSpace(SelectedDetailSpace?.Description)
            ? "Sin descripción"
            : SelectedDetailSpace!.Description;

    public string SelectedSpaceDimensions =>
        SelectedDetailSpace is null
            ? string.Empty
            : $"{DisplayText.ForQuantity(SelectedDetailSpace.Width)} × {DisplayText.ForQuantity(SelectedDetailSpace.Depth)} × {DisplayText.ForQuantity(SelectedDetailSpace.Height)} cm";

    public string SelectedSpaceChildCount => SelectedDetailSpace is null
        ? string.Empty
        : $"{_selected_detail_space_child_count} subespacio(s)";

    public string SelectedSpaceLotCount => $"{_selected_detail_space_lot_count} lote(s) de artículos";

    public string PlanEmptyMessage =>
        SelectedSpace is null
            ? "Selecciona un espacio para ver su plano."
            : "Este espacio no tiene subespacios. Usa «＋ Espacio» para agregar uno.";

    public string PlanLevelLabel =>
        SelectedSpace is null ? string.Empty : $"Subespacios de {SelectedSpace.Name}";

    public bool HasPlanLevel => SelectedSpace is not null;

    /// <summary>
    /// El área central muestra el plano 2D o la vista 3D del mismo nivel.
    /// </summary>
    public bool IsScene3DMode
    {
        get => _is_scene_3d_mode;
        private set
        {
            if (!SetProperty(ref _is_scene_3d_mode, value))
            {
                return;
            }

            OnPropertyChanged(nameof(IsPlan2DMode));
            OnPropertyChanged(nameof(PlanAreaTitle));
        }
    }

    public bool IsPlan2DMode => !IsScene3DMode;

    public string PlanAreaTitle => IsScene3DMode ? "VISTA 3D" : "PLANO 2D";

    public IReadOnlyList<SpaceLayoutItemDto> Scene3DLayout => _scene_3d_layout;

    public Guid? Scene3DViewedSpaceId => _scene_3d_viewed_space_id;

    public Guid? Scene3DSelectedSpaceId => _scene_3d_selected_space_id;

    public Guid? Scene3DHighlightSpaceId => _scene_3d_highlight_space_id;

    public IReadOnlyDictionary<Guid, int> Scene3DItemCounts => _scene_3d_item_counts;

    /// <summary>
    /// Cambia cada vez que la escena debe reconstruirse; la ventana principal
    /// escucha este valor para recargar el <c>Scene3DView</c>.
    /// </summary>
    public int Scene3DRevision => _scene_3d_revision;

    /// <summary>
    /// Contorno del espacio padre que se está explorando. Se dibuja como fondo
    /// del plano para ver su forma y tamaño reales.
    /// </summary>
    public bool HasPlanContainer => false;

    public double PlanContainerLeft => _plan_origin_x;

    public double PlanContainerTop => _plan_origin_y;

    public double PlanContainerLabelLeft => PlanContainerLeft;

    public double PlanContainerLabelTop => PlanContainerTop + PlanContainerHeight + 4;

    public double PlanContainerWidth =>
        SelectedSpace is null ? 0 : Math.Max(0, (double)SelectedSpace.Width * PlanScale);

    public double PlanContainerHeight =>
        SelectedSpace is null ? 0 : Math.Max(0, (double)SelectedSpace.Depth * PlanScale);

    /// <summary>Figura del espacio padre, en píxeles del plano.</summary>
    public Geometry PlanContainerGeometry =>
        SelectedSpace is null
            ? Geometry.Empty
            : PlanShapeGeometryBuilder.Build(
                SelectedSpace.ShapeKind,
                SelectedSpace.ShapePoints,
                PlanContainerWidth,
                PlanContainerHeight);

    public string PlanContainerLabel =>
        SelectedSpace is null
            ? string.Empty
            : $"{SelectedSpace.Name} · {DisplayText.ForQuantity(SelectedSpace.Width)} × {DisplayText.ForQuantity(SelectedSpace.Depth)} cm";

    public string SpaceTreeEmptyMessage =>
        string.IsNullOrWhiteSpace(SpaceFilterText)
            ? "Todavía no hay espacios. Crea el primero con «＋ Espacio»."
            : "Ningún espacio coincide con el filtro.";

    public string DatabasePathLabel => _inventory_service.DatabasePath;

    /// <summary>Versión instalada que se muestra abajo a la derecha.</summary>
    public string AppVersionLabel { get; } = $"Versión {AppVersionInfo.Current}";

    public string AssistantStatusLabel
    {
        get => _assistant_status;
        private set => SetProperty(ref _assistant_status, value);
    }

    public void SetAssistantStatus(string label) => AssistantStatusLabel = label;

    public async Task InitializeAsync(CancellationToken cancellation_token = default)
    {
        if (_is_initialized)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await LoadCategoriesAsync(cancellation_token);
            await LoadPreferencesAsync(cancellation_token);
            await RefreshTreeAsync(cancellation_token);
            await RefreshUnreadNotificationsAsync(cancellation_token);

            if (SpaceTree.Count > 0)
            {
                await SelectSpaceByIdInternalAsync(SpaceTree[0].Id, preserve_item: false, cancellation_token);
                StatusMessage = "Datos cargados desde la base local.";
            }
            else
            {
                StatusMessage = "No hay espacios todavía. Crea tu primera casa o habitación.";
            }

            _is_initialized = true;
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshAsync()
    {
        IsBusy = true;
        try
        {
            var current_space_id = SelectedSpace?.Id;
            var keep_item = SelectedItem is not null;

            await LoadCategoriesAsync();
            await RefreshTreeAsync();
            await RefreshUnreadNotificationsAsync();

            if (current_space_id is Guid space_id && _space_index.ContainsKey(space_id))
            {
                await SelectSpaceByIdInternalAsync(space_id, keep_item);
            }
            else if (SpaceTree.Count > 0)
            {
                await SelectSpaceByIdInternalAsync(SpaceTree[0].Id, preserve_item: false);
            }

            StatusMessage = "Datos actualizados.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SearchAsync(CancellationToken cancellation_token = default)
    {
        var search_text = SearchText.Trim();
        if (string.IsNullOrEmpty(search_text))
        {
            ClearSearch();
            return;
        }

        var result = await _inventory_service.SearchAsync(
            search_text,
            SelectedStatusFilter?.Filter,
            cancellation_token);

        if (cancellation_token.IsCancellationRequested)
        {
            return;
        }

        SearchResults.Clear();
        if (result.IsFailure)
        {
            IsSearchOpen = false;
            OnPropertyChanged(nameof(HasSearchResults));
            StatusMessage = result.Error!.Message;
            return;
        }

        foreach (var search_result in result.Value!.Results)
        {
            SearchResults.Add(search_result);
        }

        IsSearchOpen = SearchResults.Count > 0;
        OnPropertyChanged(nameof(HasSearchResults));
        StatusMessage = SearchResults.Count == 0
            ? $"Sin coincidencias para «{search_text}»."
            : $"{SearchResults.Count} coincidencia(s) para «{search_text}».";
    }

    public void ClearSearch()
    {
        _search_cancellation?.Cancel();
        SearchResults.Clear();
        IsSearchOpen = false;
        ApplySearchHighlight(null);

        if (!string.IsNullOrEmpty(_search_text))
        {
            _search_text = string.Empty;
            OnPropertyChanged(nameof(SearchText));
        }

        OnPropertyChanged(nameof(IsSearchTextEmpty));
        OnPropertyChanged(nameof(HasSearchResults));
    }

    public void CloseSearchPanel() => IsSearchOpen = false;

    public async Task SelectSpaceAsync(SpaceNodeViewModel node)
    {
        if (SelectedSpace?.Id == node.Id)
        {
            node.IsSelected = true;
            ApplySearchHighlight(null);
            return;
        }

        await SelectSpaceByIdInternalAsync(node.Id, preserve_item: false);
    }

    public async Task SelectSpaceByIdAsync(Guid space_id)
    {
        await SelectSpaceByIdInternalAsync(space_id, preserve_item: false);
    }

    public async Task SelectSearchResultAsync(SearchResultDto search_result)
    {
        IsSearchOpen = false;
        await LoadItemDetailAsync(search_result.ItemId, search_result.LocationPath);

        if (SelectedItem is null || SelectedItem.Detail.Item.Id != search_result.ItemId)
        {
            return;
        }

        var primary_space_id = ResolvePrimarySpaceId(SelectedItem.Detail);
        var highlight_id = ResolveSearchHighlightId(primary_space_id);
        _search_path_ids = BuildSearchPath(primary_space_id);
        var main_space_id = SpaceTree.FirstOrDefault()?.Id;

        // Todo ocurre en el plano principal de la casa. Si la vista estuviera
        // en otro nivel, se vuelve a la raíz; nunca se abre el interior de una
        // habitación ni de un mueble.
        if (main_space_id is Guid root_id && SelectedSpace?.Id != root_id)
        {
            await SelectSpaceByIdInternalAsync(
                root_id,
                preserve_item: true,
                search_highlight_space_id: highlight_id);
        }
        else
        {
            ApplySearchHighlight(highlight_id);
        }

        _ = DimOutsideSearchPathAsync();

        StatusMessage = $"Artículo «{search_result.Name}» en {search_result.LocationPath}.";
    }

    /// <summary>
    /// Elige qué espacio resaltar al abrir un resultado de búsqueda. El artículo
    /// puede estar dentro de una caja o un estante; en vez de bajar al interior
    /// del mueble, se resalta el contenedor de primer nivel dentro de la
    /// habitación (el mueble completo) en el plano principal de la casa.
    /// </summary>
    private Guid? ResolveSearchHighlightId(Guid? space_id)
    {
        if (space_id is not Guid id || !_space_index.TryGetValue(id, out var node))
        {
            return null;
        }

        var highlight = node;
        var visited = new HashSet<Guid>();
        while (highlight.ParentId is Guid parent_id
            && visited.Add(highlight.Id)
            && _space_index.TryGetValue(parent_id, out var parent)
            && parent.Type is not (SpaceType.Room or SpaceType.Home))
        {
            highlight = parent;
        }

        return highlight.Id;
    }

    /// <summary>Capas del plano 2D que el usuario muestra u oculta (T-12.12).</summary>
    public PlanLayerOptions PlanLayers { get; } = new();

    /// <summary>Tiempo que el resto del plano queda atenuado al abrir un resultado.</summary>
    public static TimeSpan SearchDimDuration { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Recalcula las insignias de los espacios del plano con una sola consulta.
    /// Si la capa está apagada no consulta nada, así no cuesta rendimiento.
    /// </summary>
    public async Task RefreshPlanBadgesAsync(CancellationToken cancellation_token = default)
    {
        if (!PlanLayers.ShowBadges || PlanSpaces.Count == 0)
        {
            return;
        }

        var result = await _inventory_service.ListItemsAsync(cancellation_token);
        if (result.IsFailure)
        {
            return;
        }

        _plan_badges = PlanSpaceBadges.Build(result.Value!, Today);
        foreach (var plan_space in PlanSpaces)
        {
            plan_space.ApplyBadge(_plan_badges.GetValueOrDefault(plan_space.Id, PlanSpaceBadge.Empty));
        }
    }

    /// <summary>
    /// Marca el camino hasta el artículo buscado (habitación → mueble → caja)
    /// y, mientras dura el atenuado, apaga el resto del plano.
    /// </summary>
    private void ApplySearchPathStyling()
    {
        var has_path = _search_path_ids.Count > 0 && _search_highlight_space_id is not null;
        foreach (var plan_space in PlanSpaces)
        {
            var on_path = has_path
                && plan_space.Id != _search_highlight_space_id
                && _search_path_ids.Contains(plan_space.Id);
            plan_space.IsOnSearchPath = on_path;
            plan_space.IsSearchDimmed = has_path
                && _is_search_dim_active
                && !on_path
                && plan_space.Id != _search_highlight_space_id;
        }
    }

    private async Task DimOutsideSearchPathAsync()
    {
        var generation = ++_search_dim_generation;
        _is_search_dim_active = true;
        ApplySearchPathStyling();
        await Task.Delay(SearchDimDuration);
        if (generation != _search_dim_generation)
        {
            return;
        }

        _is_search_dim_active = false;
        ApplySearchPathStyling();
    }

    private HashSet<Guid> BuildSearchPath(Guid? space_id)
    {
        var path = new HashSet<Guid>();
        var current = space_id;
        while (current is Guid id && path.Add(id) && _space_index.TryGetValue(id, out var node))
        {
            current = node.ParentId;
        }

        return path;
    }

    private void ApplySearchHighlight(Guid? space_id)
    {
        _search_highlight_space_id = space_id;
        foreach (var plan_space in PlanSpaces)
        {
            plan_space.IsSearchResult = plan_space.Id == space_id;
        }

        if (space_id is null)
        {
            _search_path_ids = [];
            _is_search_dim_active = false;
        }

        ApplySearchPathStyling();

        _scene_3d_highlight_space_id = space_id;
        OnPropertyChanged(nameof(Scene3DHighlightSpaceId));
        if (IsScene3DMode)
        {
            _scene_3d_revision++;
            OnPropertyChanged(nameof(Scene3DRevision));
        }
    }

    private T Register<T>(T command)
        where T : RelayCommandBase
    {
        _commands.Add(command);
        return command;
    }

    private void RefreshCommandStates()
    {
        foreach (var command in _commands)
        {
            command.RaiseCanExecuteChanged();
        }
    }

    private void HandleCommandError(Exception exception)
    {
        if (exception is ForbiddenOperationException)
        {
            StatusMessage = exception.Message;
            _dialog_service.ShowError(exception.Message);
            return;
        }

        AppLog.Error(nameof(MainViewModel), exception);
        StatusMessage = exception.Message;
        _dialog_service.ShowError($"Ocurrió un error inesperado: {exception.Message}");
    }

    private async Task ToggleThemeAsync()
    {
        _theme_service.Toggle();
        OnPropertyChanged(nameof(ThemeButtonText));
        OnPropertyChanged(nameof(IsDarkTheme));
        await SavePreferencesAsync();
    }

    private async Task OpenPreferencesAsync()
    {
        if (!await _dialog_service.ShowPreferencesPanelAsync())
        {
            return;
        }

        if (await LoadPreferencesAsync())
        {
            StatusMessage = "Preferencias actualizadas.";
        }
    }

    private async Task OpenLoansAsync()
    {
        if (!await _dialog_service.ShowLoansPanelAsync())
        {
            return;
        }

        await RefreshAsync();
        StatusMessage = "Préstamos actualizados.";
    }

    private async Task OpenItemsAsync()
    {
        if (await _dialog_service.ShowItemsPanelAsync() is { } picked)
        {
            await SelectSearchResultAsync(picked);
        }
    }

    private async Task OpenNotificationsAsync()
    {
        var changed = await _dialog_service.ShowNotificationsPanelAsync();
        await RefreshUnreadNotificationsAsync();

        if (changed)
        {
            StatusMessage = "Notificaciones actualizadas.";
        }
    }

    /// <summary>
    /// Muestra la vista 3D del espacio actual en el área central con el diseño
    /// completo del nivel. Si el layout no está disponible se arma uno mínimo
    /// con el espacio y sus hijos directos, para no dejar la escena vacía.
    /// </summary>
    private async Task ShowScene3DAsync()
    {
        if (SelectedSpace is not { } space)
        {
            return;
        }

        _scene_3d_selected_space_id = SelectedPlanSpace?.Id;
        OnPropertyChanged(nameof(Scene3DSelectedSpaceId));
        await ReloadPlanLayoutAsync(space.Id, CancellationToken.None);
        await RefreshScene3DAsync(space, CancellationToken.None);
        if (SelectedSpace?.Id != space.Id)
        {
            return;
        }

        IsScene3DMode = true;
    }

    private void ShowPlan2D() => IsScene3DMode = false;

    /// <summary>
    /// Vuelve a leer el diseño del nivel visible. Los cambios guardados desde
    /// el plano 2D solo actualizan sus espacios, así que la escena 3D y su
    /// historial partirían de posiciones viejas si se usara la copia anterior.
    /// </summary>
    private async Task ReloadPlanLayoutAsync(Guid space_id, CancellationToken cancellation_token)
    {
        if (_plan_view_space_id != space_id)
        {
            return;
        }

        var layout_result = await _inventory_service.GetSpaceLayoutAsync(space_id, cancellation_token);
        if (layout_result.IsSuccess && _plan_view_space_id == space_id)
        {
            _plan_layout = layout_result.Value!;
        }
    }

    /// <summary>
    /// Recalcula la escena desde el layout vigente y los conteos de artículos.
    /// Se usa al abrir la vista 3D y al navegar a otro espacio mientras está
    /// visible.
    /// </summary>
    private async Task RefreshScene3DAsync(
        SpaceDto space,
        CancellationToken cancellation_token)
    {
        var layout = _plan_view_space_id == space.Id
            && _plan_layout.Any(item => item.Id == space.Id)
                ? _plan_layout
                : Scene3DSceneBuilder.BuildFallbackLayout(space, _plan_child_spaces);
        var item_counts = await LoadItemCountsAsync(layout, cancellation_token);

        // Si el usuario navegó mientras se consultaban los conteos, la escena
        // del espacio anterior ya no corresponde.
        if (SelectedSpace?.Id != space.Id)
        {
            return;
        }

        _scene_3d_layout = layout;
        _scene_3d_viewed_space_id = space.Id;
        _scene_3d_highlight_space_id = _search_highlight_space_id;
        _scene_3d_item_counts = item_counts;
        _scene_3d_revision++;

        OnPropertyChanged(nameof(Scene3DLayout));
        OnPropertyChanged(nameof(Scene3DViewedSpaceId));
        OnPropertyChanged(nameof(Scene3DHighlightSpaceId));
        OnPropertyChanged(nameof(Scene3DItemCounts));
        OnPropertyChanged(nameof(Scene3DRevision));
    }

    /// <summary>
    /// Cuenta los artículos de todos los espacios del nivel en una sola
    /// consulta. Un fallo deja la escena sin marcadores, pero visible.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, int>> LoadItemCountsAsync(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        CancellationToken cancellation_token)
    {
        var space_ids = layout
            .Select(item => item.Id)
            .Distinct()
            .ToList();
        if (space_ids.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var result = await _inventory_service.GetSpaceItemCountsAsync(space_ids, cancellation_token);
        return result.IsSuccess
            ? result.Value!.ToDictionary(item => item.SpaceId, item => item.ItemCount)
            : new Dictionary<Guid, int>();
    }

    /// <summary>
    /// Actualiza el contador de la campana. Un fallo no interrumpe la pantalla
    /// principal: el aviso se reintenta en la próxima actualización.
    /// </summary>
    private async Task RefreshUnreadNotificationsAsync(CancellationToken cancellation_token = default)
    {
        var result = await _inventory_service.GetNotificationsAsync(
            only_unread: true,
            cancellation_token);

        if (result.IsSuccess)
        {
            UnreadNotificationCount = result.Value!.Count;
        }

        var loans = await _inventory_service.GetLoansAsync(cancellation_token: cancellation_token);
        if (loans.IsSuccess)
        {
            var today = Today;
            var active_loans = loans.Value!
                .Where(loan => loan.ReturnedAtUtc is null && loan.Status != HomeInventory.Domain.Loans.LoanStatus.Returned)
                .ToList();
            ActiveLoanCount = active_loans.Count;
            OverdueLoanCount = active_loans.Count(loan => loan.ExpectedReturnDate < today);
        }
    }

    private async Task<bool> LoadPreferencesAsync(CancellationToken cancellation_token = default)
    {
        var result = await _inventory_service.GetPreferencesAsync(cancellation_token);
        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return false;
        }

        _preferences = result.Value;
        _theme_service.Apply(_preferences!.Theme == ThemeMode.Dark);
        OnPropertyChanged(nameof(ThemeButtonText));
        OnPropertyChanged(nameof(IsDarkTheme));
        return true;
    }

    private async Task SavePreferencesAsync()
    {
        var preferences = _preferences ?? new UserPreferencesDto(
            ThemeMode.Dark,
            "es",
            UnitOfMeasure.Unit);
        var updated = preferences with
        {
            Theme = _theme_service.IsDark ? ThemeMode.Dark : ThemeMode.Light
        };

        var result = await _inventory_service.UpdatePreferencesAsync(new UpdatePreferencesCommand(
            updated.Theme,
            updated.Language,
            updated.DefaultUnit));
        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return;
        }

        _preferences = result.Value;
    }

    // El panel de cuenta queda abierto sin bloquear el comando: el segundo clic
    // en el botón lo cierra. Con un servicio sin paneles termina en el acto.
    private async void ChangePassword()
    {
        try
        {
            if (await _dialog_service.ShowAccountPanelAsync())
            {
                StatusMessage = "Contraseña actualizada.";
            }
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
        }
    }

    private async void OpenSecurity()
    {
        try
        {
            await _dialog_service.ShowSecurityPanelAsync();
            OnPropertyChanged(nameof(IsReadOnlyAccount));
            OnPropertyChanged(nameof(CanManageSecurity));
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
        }
    }

    private async Task LoadCategoriesAsync(CancellationToken cancellation_token = default)
    {
        var result = await _inventory_service.GetCategoriesAsync(cancellation_token);
        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return;
        }

        Categories.Clear();
        foreach (var category in result.Value!)
        {
            Categories.Add(category);
        }

        QuickAddCategory = Categories.FirstOrDefault(category => category.Id == QuickAddCategory?.Id)
            ?? Categories.FirstOrDefault();
    }

    private async Task RefreshTreeAsync(CancellationToken cancellation_token = default)
    {
        var result = await _inventory_service.GetSpaceTreeAsync(cancellation_token);
        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return;
        }

        _space_tree_data = result.Value!;
        _space_index.Clear();
        IndexNodes(_space_tree_data);
        ApplySpaceFilter();
        RebuildStorableSpaces();
        OnPropertyChanged(nameof(SpaceCountLabel));
    }

    private void IndexNodes(IReadOnlyList<SpaceTreeItemDto> nodes)
    {
        foreach (var node in nodes)
        {
            _space_index[node.Id] = node;
            IndexNodes(node.Children);
        }
    }

    private void ApplySpaceFilter()
    {
        SpaceTree.Clear();
        var filter_text = SpaceFilterText.Trim();
        var nodes = _space_tree_data
            .Select(node => new SpaceNodeViewModel(node))
            .ToList();

        if (!string.IsNullOrEmpty(filter_text))
        {
            nodes = nodes
                .Select(node => node.CloneFiltered(candidate => candidate.Matches(filter_text)))
                .Where(node => node is not null)
                .Select(node => node!)
                .ToList();
        }

        foreach (var node in nodes)
        {
            SpaceTree.Add(node);
        }

        if (SelectedSpace is { } selected_space)
        {
            SelectTreeNode(selected_space.Id);
        }

        OnPropertyChanged(nameof(SpaceTreeEmptyMessage));
        OnPropertyChanged(nameof(IsSpaceTreeEmpty));
    }

    private void OnMovePickerTargetChanged(Guid? space_id)
    {
        _is_syncing_move_picker = true;
        try
        {
            MoveTargetSpace = StorableSpaces.FirstOrDefault(option => option.Id == space_id);
        }
        finally
        {
            _is_syncing_move_picker = false;
        }
    }

    private void RebuildStorableSpaces()
    {
        StorableSpaces.Clear();
        foreach (var option in SpaceOptionsBuilder.Build(_space_tree_data).Where(option => option.CanStoreItems))
        {
            StorableSpaces.Add(option);
        }

        MovePicker.SetTree(_space_tree_data);
        MovePicker.Show(MoveTargetSpace?.Id);

        RefreshCommandStates();
    }

    private async Task SelectSpaceByIdInternalAsync(
        Guid space_id,
        bool preserve_item,
        CancellationToken cancellation_token = default,
        Guid? search_highlight_space_id = null,
        bool preserve_plan_history = false)
    {
        var result = await _inventory_service.GetSpaceContentsAsync(space_id, cancellation_token);
        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return;
        }

        var contents = result.Value!;
        var is_navigating_to_another_space = SelectedSpace?.Id != contents.Space.Id;
        SelectedSpace = contents.Space;
        SetSelectedDetailSpace(contents.Space, contents.ChildSpaces.Count, contents.StockLots);
        SelectTreeNode(space_id);
        if (is_navigating_to_another_space)
        {
            SetScene3DSelection(null);
        }
        // El historial es uno solo para el plano 2D y el editor 3D (T-10.05):
        // recargar el mismo nivel (duplicar, crear un sub mueble, editar en el
        // formulario o pasar entre vistas) lo conserva; solo cambiar de nivel lo vacía.
        var is_same_plan_level = _plan_view_space_id == space_id;
        var layout_result = await _inventory_service.GetSpaceLayoutAsync(space_id, cancellation_token);
        _plan_layout = layout_result.IsSuccess ? layout_result.Value! : [];
        _selected_plan_wall_index = -1;
        _wall_edit_original = null;
        _wall_edit_preview = null;
        RaisePlanWallSelectionProperties();
        _plan_view_space_id = space_id;
        var nested_spaces = BuildNestedSpaces(contents, layout_result);

        SpaceLots.Clear();
        foreach (var lot in contents.StockLots
                     .OrderBy(lot => lot.ItemName)
                     .ThenBy(lot => lot.ExpiryDate))
        {
            SpaceLots.Add(new SpaceLotRowViewModel(lot, Today));
        }

        SelectedSpaceLot = SpaceLots.FirstOrDefault();
        BuildBreadcrumbs(contents.Space);
        BuildPlan(
            contents.ChildSpaces,
            nested_spaces,
            search_highlight_space_id,
            clear_history: !preserve_plan_history && !is_same_plan_level);
        await RefreshPlanBadgesAsync(cancellation_token);
        await RefreshContentRowsAsync(null, cancellation_token);

        if (IsScene3DMode)
        {
            await RefreshScene3DAsync(contents.Space, cancellation_token);
        }

        if (!preserve_item)
        {
            SelectedItem = null;
            SelectedItemLot = null;
            ItemPhoto = null;
            MoveTargetSpace = null;
        }

        OnPropertyChanged(nameof(HasSpaceLots));
        OnPropertyChanged(nameof(SelectedSpaceLotCount));
        OnPropertyChanged(nameof(SelectedSpaceChildCount));
        OnPropertyChanged(nameof(HasPlanSpaces));
        OnPropertyChanged(nameof(PlanEmptyMessage));
        StatusMessage = $"{contents.Space.Name}: {PlanSpaces.Count} subespacio(s), {SpaceLots.Count} lote(s).";
        RefreshCommandStates();
    }

    private void SelectTreeNode(Guid space_id)
    {
        TrySelectTreeNode(SpaceTree, space_id);
    }

    private static bool TrySelectTreeNode(IEnumerable<SpaceNodeViewModel> nodes, Guid space_id)
    {
        foreach (var node in nodes)
        {
            if (node.Id == space_id)
            {
                node.IsSelected = true;
                return true;
            }

            if (TrySelectTreeNode(node.Children, space_id))
            {
                node.IsExpanded = true;
                return true;
            }
        }

        return false;
    }

    private void BuildBreadcrumbs(SpaceDto space)
    {
        Breadcrumbs.Clear();
        var parts = new List<BreadcrumbItem>();
        var visited_ids = new HashSet<Guid>();
        SpaceTreeItemDto? current = _space_index.TryGetValue(space.Id, out var node) ? node : null;

        while (current is not null && visited_ids.Add(current.Id))
        {
            parts.Add(new BreadcrumbItem(current.Id, current.Name));
            current = current.ParentId.HasValue && _space_index.TryGetValue(current.ParentId.Value, out var parent)
                ? parent
                : null;
        }

        parts.Reverse();
        for (var index = 0; index < parts.Count; index++)
        {
            Breadcrumbs.Add(parts[index] with { IsCurrent = index == parts.Count - 1 });
        }
    }

    private void BuildPlan(
        IReadOnlyList<SpaceDto> child_spaces,
        IReadOnlyList<NestedPlanSpace>? nested_spaces = null,
        Guid? search_highlight_space_id = null,
        bool clear_history = true)
    {
        _plan_child_spaces = child_spaces;
        SelectedPlanSpace = null;
        _focused_plan_space_id = null;
        _search_highlight_space_id = search_highlight_space_id;
        if (clear_history)
        {
            _plan_history.Clear();
            RaisePlanHistoryChanged();
        }

        PlanSpaces.Clear();

        var layout_by_id = _plan_layout.ToDictionary(item => item.Id);
        foreach (var geometry in PlanSpaceLayoutBuilder.Build(child_spaces))
        {
            var with_walls = layout_by_id.TryGetValue(geometry.Id, out var layout_item)
                ? geometry with { Walls = layout_item.Walls }
                : geometry;
            AddPlanSpace(new PlanSpaceViewModel(with_walls), search_highlight_space_id);
        }

        if (nested_spaces is not null)
        {
            foreach (var nested in nested_spaces
                         .OrderBy(candidate => candidate.Level)
                         .ThenBy(candidate => candidate.Item.Name))
            {
                AddPlanSpace(
                    new PlanSpaceViewModel(ToPlanGeometry(nested.Item))
                    {
                        NestingLevel = nested.Level
                    },
                    search_highlight_space_id);
            }
        }

        UpdatePlanPickability();
        ApplySearchPathStyling();

        // Se recalcula el origen y el lienzo con los espacios ya cargados para
        // que la rotación no quede recortada al abrir el nivel.
        ApplyPlanScale();
    }

    /// <summary>
    /// Igual que en 3D, un sub espacio (hijo de un mueble, no de una habitación)
    /// solo recibe clics cuando su contenedor es el espacio seleccionado o uno de
    /// sus ancestros. El primer clic toma el mueble y el segundo, el sub espacio
    /// que quede bajo el puntero.
    /// </summary>
    private void UpdatePlanPickability()
    {
        var spaces_by_id = new Dictionary<Guid, PlanSpaceViewModel>();
        foreach (var plan_space in PlanSpaces)
        {
            spaces_by_id.TryAdd(plan_space.Id, plan_space);
        }

        var selected_chain = new HashSet<Guid>();
        var current = _selected_plan_space;
        while (current is not null && selected_chain.Add(current.Id))
        {
            current = current.ParentId is Guid parent_id
                && spaces_by_id.TryGetValue(parent_id, out var parent)
                    ? parent
                    : null;
        }

        foreach (var plan_space in PlanSpaces)
        {
            plan_space.IsPickable = plan_space.ParentId is not Guid parent_id
                || !spaces_by_id.TryGetValue(parent_id, out var parent)
                || parent.Type is SpaceType.Room or SpaceType.Home
                || selected_chain.Contains(parent_id);
        }
    }

    private Task FocusPlanSpaceAsync(PlanSpaceViewModel? plan_space)
    {
        if (plan_space is null)
        {
            return Task.CompletedTask;
        }

        // Si se hace doble clic en un espacio anidado (un mueble o un estante),
        // el enfoque pasa a la habitación que lo contiene para poder seguir
        // editando su contenido sin salir del nivel.
        var focus_space = plan_space;
        var visited = new HashSet<Guid>();
        while (focus_space.IsNested
            && visited.Add(focus_space.Id)
            && focus_space.ParentId is Guid parent_id
            && PlanSpaces.FirstOrDefault(candidate => candidate.Id == parent_id) is { } parent)
        {
            focus_space = parent;
        }

        _focused_plan_space_id = focus_space.Id;
        foreach (var candidate in PlanSpaces)
        {
            var is_descendant = candidate.IsNested
                && HasAncestor(candidate, [_focused_plan_space_id.Value]);
            candidate.IsEditEnabled = candidate.Id == _focused_plan_space_id || is_descendant;
            candidate.IsNestedEditEnabled = is_descendant;
        }

        PlanZoom = Math.Max(PlanZoom, 1.5);
        SelectPlanSpace(focus_space);
        StatusMessage =
            $"Enfoque en «{focus_space.Name}». Doble clic en otro espacio para cambiar de enfoque.";
        return Task.CompletedTask;
    }

    private void ResetPlanView()
    {
        _focused_plan_space_id = null;
        foreach (var candidate in PlanSpaces)
        {
            candidate.IsEditEnabled = true;
            candidate.IsNestedEditEnabled = false;
        }

        PlanZoom = 1.0;
        PlanRotation = 0;
    }

    private void RotatePlan(double delta_degrees) => PlanRotation += delta_degrees;

    private static double NormalizePlanRotation(double degrees)
    {
        var normalized = degrees % 360;
        return normalized < 0 ? normalized + 360 : normalized;
    }

    private void AddPlanSpace(PlanSpaceViewModel plan_space, Guid? search_highlight_space_id)
    {
        plan_space.ApplyScale(PlanScale, _plan_origin_x, _plan_origin_y);
        plan_space.PropertyChanged += OnPlanSpaceGeometryChanged;
        plan_space.IsSearchResult = plan_space.Id == search_highlight_space_id;
        plan_space.ApplyBadge(_plan_badges.GetValueOrDefault(plan_space.Id, PlanSpaceBadge.Empty));
        plan_space.IsDoorPlacementInvalid = ActivePlanTool == PlanToolKind.Door && !plan_space.IsNested;
        PlanSpaces.Add(plan_space);
    }

    private void OnPlanSpaceGeometryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlanSpaceViewModel.ShapeGeometry)
            && sender is PlanSpaceViewModel { IsNested: false, Type: SpaceType.Room })
        {
            RebuildPlanBoundaries();
        }
    }

    private void RebuildPlanBoundaries()
    {
        var rooms = PlanSpaces
            .Where(plan_space => !plan_space.IsNested && plan_space.Type == SpaceType.Room)
            .Select(CreateBoundaryRoom)
            .ToList();
        if (rooms.Count == 0)
        {
            return;
        }

        foreach (var plan_space in PlanSpaces.Where(plan_space =>
                     !plan_space.IsNested && plan_space.Type == SpaceType.Room))
        {
            var room = rooms.First(candidate => candidate.SpaceId == plan_space.Id);
            plan_space.ApplyBoundaryGeometry(
                PlanRoomBoundaryBuilder.BuildGeometry(room, rooms, PlanScale));
        }
    }

    private static PlanDoorRoom CreateBoundaryRoom(PlanSpaceViewModel plan_space) =>
        new(
            plan_space.Id,
            plan_space.Name,
            plan_space.Type,
            plan_space.PositionX,
            plan_space.PositionZ,
            plan_space.WidthCentimeters,
            plan_space.DepthCentimeters,
            plan_space.RotationYDegrees,
            plan_space.ShapeKind,
            plan_space.ShapePoints,
            plan_space.Walls);

    private static PlanSpaceGeometry ToPlanGeometry(SpaceLayoutItemDto space) =>
        new(
            space.Id,
            space.Name,
            space.Type,
            PlanSpaceColor.Normalize(space.Color, space.Type),
            space.AbsoluteX,
            space.AbsoluteZ,
            space.Width,
            space.Depth,
            space.RotationYDegrees,
            0,
            space.ShapeKind,
            space.ShapePoints,
            space.ParentId)
        {
            Walls = space.Walls
        };

    /// <summary>
    /// Calcula la posición de cada descendiente respecto del espacio que se
    /// está viendo y su nivel de anidamiento, para dibujar los espacios dentro
    /// de espacios en la vista general.
    /// </summary>
    private static IReadOnlyList<NestedPlanSpace> BuildNestedSpaces(
        SpaceContentsDto contents,
        Result<IReadOnlyList<SpaceLayoutItemDto>> layout_result)
    {
        if (layout_result.IsFailure)
        {
            return [];
        }

        var layout = layout_result.Value!;
        var current = layout.FirstOrDefault(candidate => candidate.Id == contents.Space.Id);
        if (current is null)
        {
            return [];
        }

        var direct_child_ids = contents.ChildSpaces.Select(space => space.Id).ToHashSet();
        var depth_by_id = new Dictionary<Guid, int>();
        var spaces_by_id = layout.ToDictionary(space => space.Id);

        int DepthOf(Guid space_id)
        {
            if (depth_by_id.TryGetValue(space_id, out var known_depth))
            {
                return known_depth;
            }

            var depth = 0;
            var cursor = spaces_by_id.GetValueOrDefault(space_id);
            var visited = new HashSet<Guid>();
            while (cursor?.ParentId is Guid parent_id
                && parent_id != current.Id
                && visited.Add(cursor.Id)
                && spaces_by_id.TryGetValue(parent_id, out var parent))
            {
                depth++;
                cursor = parent;
            }

            depth_by_id[space_id] = depth;
            return depth;
        }

        return layout
            .Where(space => space.Id != current.Id && !direct_child_ids.Contains(space.Id))
            .Select(space => new NestedPlanSpace(
                space with
                {
                    AbsoluteX = space.AbsoluteX - current.AbsoluteX,
                    AbsoluteZ = space.AbsoluteZ - current.AbsoluteZ
                },
                DepthOf(space.Id)))
            .ToList();
    }

    private sealed record NestedPlanSpace(SpaceLayoutItemDto Item, int Level);

    private double PlanScale => base_plan_scale * PlanZoom;

    /// <summary>
    /// Marca un subespacio del plano como seleccionado (o quita la selección si
    /// recibe <c>null</c>) para resaltarlo sin cambiar de nivel.
    /// </summary>
    public void SelectPlanSpace(PlanSpaceViewModel? plan_space, bool additive = false)
    {
        if (plan_space is null)
        {
            foreach (var candidate in PlanSpaces)
            {
                candidate.IsSelected = false;
            }

            ClearSelectedItemDetail();
            ClearPlanWallSelection();
            SelectedPlanSpace = null;
            SetScene3DSelection(null);
            SetCurrentSpaceAsDetailTarget();
            StatusMessage = "Ningún espacio seleccionado.";
            return;
        }

        ClearSelectedItemDetail();
        ClearPlanWallSelection();
        if (!additive)
        {
            foreach (var candidate in PlanSpaces)
            {
                candidate.IsSelected = false;
            }
        }

        plan_space.IsSelected = additive ? !plan_space.IsSelected : true;
        var selected_plan_space = additive && !plan_space.IsSelected
            ? PlanSpaces.LastOrDefault(candidate => candidate.IsSelected)
            : plan_space;
        SelectedPlanSpace = selected_plan_space;
        SetScene3DSelection(selected_plan_space?.Id);
        SelectedDetailSpace = null;
        StatusMessage =
            $"{PlanSpaces.Count(candidate => candidate.IsSelected)} espacio(s) seleccionado(s) · "
            + $"{DisplayText.ForQuantity(plan_space.PositionX)} × {DisplayText.ForQuantity(plan_space.PositionZ)} cm · "
            + "Ctrl + clic para seleccionar varios.";
    }

    /// <summary>
    /// Espacio que debe seleccionar un clic sobre <paramref name="clicked_space"/>,
    /// con la misma regla que la vista 3D (<see cref="Scene3DSelectionResolver"/>):
    /// el primer clic selecciona siempre el mueble principal y, con él
    /// seleccionado, cada clic baja un nivel hasta el sub mueble clicado. Un clic
    /// sobre un hermano del sub mueble seleccionado lo elige directamente. Las
    /// habitaciones y la casa no cuentan como nivel: se eligen solo cuando el
    /// clic cae sobre ellas. La regla no depende del enfoque: con una habitación
    /// enfocada sus sub muebles también son editables y antes se elegían de
    /// entrada, sin mostrar el mueble que los contiene.
    /// </summary>
    public PlanSpaceViewModel ResolvePlanClickTarget(PlanSpaceViewModel clicked_space)
    {
        ArgumentNullException.ThrowIfNull(clicked_space);

        // Cadena desde el mueble principal hasta el espacio clicado.
        var chain = new List<PlanSpaceViewModel> { clicked_space };
        var visited = new HashSet<Guid> { clicked_space.Id };
        var cursor = clicked_space;
        while (cursor.ParentId is Guid parent_id
            && visited.Add(parent_id)
            && PlanSpaces.FirstOrDefault(candidate => candidate.Id == parent_id) is { } parent
            && parent.Type is not (SpaceType.Room or SpaceType.Home))
        {
            chain.Insert(0, parent);
            cursor = parent;
        }

        if (SelectedPlanSpace is not { } selected)
        {
            return chain[0];
        }

        var selected_index = chain.FindIndex(candidate => candidate.Id == selected.Id);
        if (selected_index >= 0)
        {
            return chain[Math.Min(selected_index + 1, chain.Count - 1)];
        }

        // Si la selección está dentro de un mueble de la cadena, se queda en su
        // mismo nivel: así se pasa de un sub mueble a su hermano en un clic.
        var selected_ancestors = new HashSet<Guid>();
        var ancestor_cursor = selected;
        while (ancestor_cursor.ParentId is Guid ancestor_id
            && selected_ancestors.Add(ancestor_id)
            && PlanSpaces.FirstOrDefault(candidate => candidate.Id == ancestor_id) is { } ancestor)
        {
            ancestor_cursor = ancestor;
        }

        var ancestor_index = chain.FindLastIndex(candidate => selected_ancestors.Contains(candidate.Id));
        return ancestor_index >= 0 && ancestor_index + 1 < chain.Count
            ? chain[ancestor_index + 1]
            : chain[0];
    }

    public void ActivateSelectedPlanSpace(PlanSpaceViewModel plan_space)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        ClearSelectedItemDetail();
        ClearPlanWallSelection();
        SelectedPlanSpace = plan_space;
        SetScene3DSelection(plan_space.Id);
        SelectedDetailSpace = null;
    }

    public void SelectPlanSpacesInRect(Rect selection_rect, bool additive = false)
    {
        ClearSelectedItemDetail();
        ClearPlanWallSelection();
        if (!additive)
        {
            foreach (var candidate in PlanSpaces)
            {
                candidate.IsSelected = false;
            }
        }

        foreach (var candidate in PlanSpaces.Where(plan_space => plan_space.IsInteractive))
        {
            var candidate_rect = new Rect(
                candidate.Left,
                candidate.Top,
                candidate.Width,
                candidate.Height);
            if (selection_rect.IntersectsWith(candidate_rect))
            {
                candidate.IsSelected = true;
            }
        }

        SelectedPlanSpace = PlanSpaces.LastOrDefault(candidate => candidate.IsSelected);
        SetScene3DSelection(SelectedPlanSpace?.Id);
        SelectedDetailSpace = null;
        StatusMessage = $"{PlanSpaces.Count(candidate => candidate.IsSelected)} espacio(s) seleccionado(s).";
    }

    /// <summary>
    /// Vuelve a armar la tabla plana con los elementos del espacio indicado.
    /// Sin id usa la selección del plano y, si tampoco hay, el espacio visto.
    /// </summary>
    public async Task RefreshContentRowsAsync(
        Guid? space_id = null,
        CancellationToken cancellation_token = default)
    {
        var target_id = space_id ?? SelectedPlanSpace?.Id ?? SelectedSpace?.Id;
        if (target_id is not Guid resolved_id)
        {
            ClearContentRows();
            return;
        }

        SpaceDto target_space;
        IReadOnlyList<SpaceDto> child_spaces;
        IReadOnlyList<SpaceStockLotDto> lots;

        if (resolved_id == SelectedSpace?.Id && SelectedSpace is { } viewed_space)
        {
            // El espacio visto ya está cargado: se reutilizan sus datos para no
            // repetir la consulta cada vez que se quita la selección.
            target_space = viewed_space;
            child_spaces = _plan_child_spaces;
            lots = SpaceLots
                .Select(lot => new SpaceStockLotDto(
                    lot.LotId,
                    lot.ItemId,
                    lot.ItemName,
                    lot.Quantity,
                    lot.Unit,
                    lot.ExpiryDate,
                    lot.Status))
                .ToList();
        }
        else
        {
            var result = await _inventory_service.GetSpaceContentsAsync(resolved_id, cancellation_token);
            if (result.IsFailure)
            {
                StatusMessage = result.Error!.Message;
                ClearContentRows();
                return;
            }

            target_space = result.Value!.Space;
            child_spaces = result.Value.ChildSpaces;
            lots = result.Value.StockLots;
        }

        // La ubicación debe ser la ruta completa del espacio, no solo las migas
        // visibles, para que un mueble seleccionado muestre también su habitación.
        var location = BuildLocationPathForSpaceId(target_space.Id);
        if (string.IsNullOrWhiteSpace(location))
        {
            location = target_space.Name;
        }

        SetSelectedDetailSpace(target_space, child_spaces.Count, lots);

        var rows = child_spaces
            .OrderBy(child => child.Name)
            .Select(child =>
            {
                var child_location = BuildLocationPathForSpaceId(child.Id);
                return SpaceContentRowViewModel.ForSpace(
                    child,
                    target_space.Name,
                    string.IsNullOrWhiteSpace(child_location) ? child.Name : child_location);
            })
            .Concat(lots
                .GroupBy(lot => lot.ItemId)
                .OrderBy(group => group.First().ItemName)
                .Select(group => SpaceContentRowViewModel.ForItem(
                    group.Key,
                    group.First().ItemName,
                    group.ToList(),
                    target_space.Name,
                    location,
                    Today)))
            .ToList();

        _content_space_id = target_space.Id;
        _content_parent_id = target_space.Id == SelectedSpace?.Id ? SelectedSpace.ParentId : target_space.ParentId;
        _content_space_name = target_space.Name;
        SelectedContentRow = null;
        ContentRows.Clear();
        foreach (var row in rows)
        {
            ContentRows.Add(row);
        }

        OnPropertyChanged(nameof(ContentTableTitle));
        OnPropertyChanged(nameof(ContentGoUpToolTip));
        ContentGoUpCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(ContentTableSummary));
        OnPropertyChanged(nameof(CanQuickAdd));
        OnPropertyChanged(nameof(QuickAddHint));
        QuickAddCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(HasContentRows));
    }

    /// <summary>Actualiza la tabla según el subespacio seleccionado en el plano.</summary>
    public Task RefreshPlanSelectionContentsAsync(CancellationToken cancellation_token = default) =>
        RefreshContentRowsAsync(SelectedPlanSpace?.Id, cancellation_token);

    /// <summary>
    /// Aplica una selección hecha en la vista 3D sin cambiar de nivel: resalta
    /// el subespacio equivalente del plano y actualiza la tabla inferior.
    /// </summary>
    public async Task SelectSharedSpaceAsync(
        Guid? space_id,
        CancellationToken cancellation_token = default)
    {
        SetScene3DSelection(space_id);

        if (space_id is Guid shared_id
            && PlanSpaces.FirstOrDefault(candidate => candidate.Id == shared_id) is { } plan_space)
        {
            SelectPlanSpace(plan_space);
        }
        else if (space_id is null)
        {
            SelectPlanSpace(null);
        }
        else
        {
            ClearSelectedItemDetail();
            ClearPlanWallSelection();
            SelectedPlanSpace = null;
            foreach (var candidate in PlanSpaces)
            {
                candidate.IsSelected = false;
            }

            SelectedDetailSpace = null;
        }

        await RefreshContentRowsAsync(space_id, cancellation_token);
    }

    /// <summary>
    /// Selecciona una fila de la tabla. Las filas de artículo abren su detalle;
    /// las de subespacio lo resaltan en el plano y muestran su contenido.
    /// </summary>
    public async Task SelectContentRowAsync(
        SpaceContentRowViewModel? row,
        CancellationToken cancellation_token = default)
    {
        SelectedContentRow = row;
        if (row is null)
        {
            return;
        }

        if (row.ItemId is Guid item_id)
        {
            await LoadItemDetailAsync(item_id, string.Empty);
            StatusMessage = $"{row.Name} · {row.LocationLabel}.";
            return;
        }

        if (row.SpaceId is Guid space_id)
        {
            if (PlanSpaces.FirstOrDefault(candidate => candidate.Id == space_id) is { } plan_space)
            {
                SelectPlanSpace(plan_space);
            }

            await RefreshContentRowsAsync(space_id, cancellation_token);
        }
    }

    private void ClearContentRows()
    {
        _content_space_id = null;
        _content_parent_id = null;
        _content_space_name = string.Empty;
        SelectedContentRow = null;
        SetSelectedDetailSpace(null, 0, []);
        ContentRows.Clear();
        OnPropertyChanged(nameof(ContentTableTitle));
        OnPropertyChanged(nameof(ContentGoUpToolTip));
        ContentGoUpCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(ContentTableSummary));
        OnPropertyChanged(nameof(HasContentRows));
        OnPropertyChanged(nameof(CanQuickAdd));
        OnPropertyChanged(nameof(QuickAddHint));
        QuickAddCommand.RaiseCanExecuteChanged();
    }

    private void SetSelectedDetailSpace(
        SpaceDto? space,
        int child_count,
        IReadOnlyList<SpaceStockLotDto> lots)
    {
        SelectedDetailSpace = space;
        _selected_detail_space_child_count = child_count;
        _selected_detail_space_lot_count = lots.Count;
        DetailSpaceLots.Clear();
        foreach (var lot in lots
                     .OrderBy(candidate => candidate.ItemName)
                     .ThenBy(candidate => candidate.ExpiryDate))
        {
            DetailSpaceLots.Add(new SpaceLotRowViewModel(lot, Today));
        }

        RaiseSpaceDetailProperties();
    }

    private void SetCurrentSpaceAsDetailTarget()
    {
        var lots = SpaceLots
            .Select(lot => new SpaceStockLotDto(
                lot.LotId,
                lot.ItemId,
                lot.ItemName,
                lot.Quantity,
                lot.Unit,
                lot.ExpiryDate,
                lot.Status))
            .ToList();
        SetSelectedDetailSpace(SelectedSpace, _plan_child_spaces.Count, lots);
    }

    private void ClearSelectedItemDetail()
    {
        if (SelectedItem is null)
        {
            return;
        }

        SelectedItem = null;
        SelectedItemLot = null;
        ItemPhoto = null;
        MoveTargetSpace = null;
    }

    private void ClearSpatialSelectionForItem()
    {
        foreach (var candidate in PlanSpaces)
        {
            candidate.IsSelected = false;
        }

        SelectedPlanSpace = null;
        ClearPlanWallSelection();
        SetScene3DSelection(null);
        SelectedDetailSpace = null;
    }

    private void SetScene3DSelection(Guid? space_id)
    {
        if (_scene_3d_selected_space_id == space_id)
        {
            return;
        }

        _scene_3d_selected_space_id = space_id;
        OnPropertyChanged(nameof(Scene3DSelectedSpaceId));
    }

    private void ClearPlanWallSelection()
    {
        if (_selected_plan_wall_index < 0)
        {
            return;
        }

        _selected_plan_wall_index = -1;
        RebuildPlanOpenings();
        RaisePlanWallSelectionProperties();
    }

    public void MovePlanSpaceGroup(
        PlanSpaceViewModel moving_space,
        decimal position_x_centimeters,
        decimal position_z_centimeters)
    {
        ArgumentNullException.ThrowIfNull(moving_space);

        var delta_x = position_x_centimeters - moving_space.PositionX;
        var delta_z = position_z_centimeters - moving_space.PositionZ;
        var selected_spaces = PlanSpaces
            .Where(candidate => candidate.IsSelected && candidate.IsInteractive)
            .ToList();
        if (!selected_spaces.Contains(moving_space))
        {
            selected_spaces = [moving_space];
        }

        var moving_ids = selected_spaces.Select(candidate => candidate.Id).ToHashSet();
        var descendants = PlanSpaces
            .Where(candidate => candidate.IsNested && HasAncestor(candidate, moving_ids))
            .ToList();

        foreach (var candidate in selected_spaces.Concat(descendants).Distinct())
        {
            candidate.MoveToCentimeters(
                candidate.PositionX + delta_x,
                candidate.PositionZ + delta_z);
        }
    }

    public void RevertPlanSpaceGroup(PlanSpaceViewModel moving_space)
    {
        ArgumentNullException.ThrowIfNull(moving_space);

        var selected_ids = PlanSpaces
            .Where(candidate => candidate.IsSelected && candidate.IsInteractive)
            .Select(candidate => candidate.Id)
            .ToHashSet();
        if (!selected_ids.Contains(moving_space.Id))
        {
            selected_ids.Add(moving_space.Id);
        }

        foreach (var candidate in PlanSpaces.Where(plan_space =>
                     selected_ids.Contains(plan_space.Id)
                     || (plan_space.IsNested && HasAncestor(plan_space, selected_ids))))
        {
            candidate.RevertPosition();
        }
    }

    public async Task<bool> MovePlanSpacesAsync(
        PlanSpaceViewModel moving_space,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(moving_space);

        var spaces = PlanSpaces
            .Where(candidate => candidate.IsSelected && candidate.IsInteractive)
            .ToList();
        if (!spaces.Contains(moving_space))
        {
            spaces = [moving_space];
        }

        foreach (var candidate in spaces)
        {
            if (!await MovePlanSpaceAsync(
                    candidate,
                    candidate.PositionX,
                    candidate.PositionZ,
                    cancellation_token))
            {
                RevertPlanSpaceGroup(moving_space);
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Busca el espacio que está debajo del puntero y que puede contener al que
    /// se arrastra. Se prefiere el más pequeño para que un mueble dentro de una
    /// habitación gane frente a la habitación completa.
    /// </summary>
    public PlanSpaceViewModel? FindPlanReparentTarget(
        PlanSpaceViewModel moving_space,
        double position_x_pixels,
        double position_y_pixels)
    {
        ArgumentNullException.ThrowIfNull(moving_space);
        if (!moving_space.IsInteractive)
        {
            return null;
        }

        return PlanSpaces
            .Where(candidate => candidate.IsInteractive
                && candidate.Id != moving_space.Id
                && candidate.ParentId != moving_space.Id
                && candidate.Id != moving_space.ParentId
                && Space.CanContain(candidate.Type, moving_space.Type)
                && !HasAncestor(candidate, [moving_space.Id]))
            .Where(candidate => new Rect(
                    candidate.Left,
                    candidate.Top,
                    Math.Max(1, candidate.Width),
                    Math.Max(1, candidate.Height))
                .Contains(position_x_pixels, position_y_pixels))
            .OrderBy(candidate => candidate.Width * candidate.Height)
            .FirstOrDefault();
    }

    /// <summary>Marca el espacio que recibirá al que se está arrastrando.</summary>
    public void SetPlanReparentTarget(PlanSpaceViewModel? target)
    {
        foreach (var candidate in PlanSpaces)
        {
            candidate.IsReparentTarget = candidate == target;
        }

        if (target is not null)
        {
            StatusMessage = $"Suelta para mover el espacio dentro de «{target.Name}».";
        }
    }

    public void ClearPlanReparentTarget() => SetPlanReparentTarget(null);

    /// <summary>
    /// Cambia el padre del espacio arrastrado conservando el punto donde se
    /// soltó. El padre nuevo valida límites y colisiones. Los descendientes se
    /// mueven con él porque sus posiciones son relativas. Si algo falla, el
    /// espacio vuelve a su posición y padre anteriores.
    /// </summary>
    public async Task<bool> MovePlanSpaceToParentAsync(
        PlanSpaceViewModel moving_space,
        PlanSpaceViewModel new_parent,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(moving_space);
        ArgumentNullException.ThrowIfNull(new_parent);

        if (new_parent.Id == moving_space.ParentId)
        {
            return await MovePlanSpacesAsync(moving_space, cancellation_token);
        }

        var before = moving_space.CommittedLayout;
        var parent_position_x = new_parent.PositionX;
        var parent_position_z = new_parent.PositionZ;
        var local_x = Math.Round(moving_space.PositionX - parent_position_x, 2);
        var local_z = Math.Round(moving_space.PositionZ - parent_position_z, 2);

        Result result;
        try
        {
            result = await _inventory_service.MoveSpaceAsync(
                new MoveSpaceCommand(
                    moving_space.Id,
                    new_parent.Id,
                    moving_space.IsNested ? null : moving_space.Version,
                    local_x,
                    local_z),
                cancellation_token);
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
            RevertPlanSpaceGroup(moving_space);
            return false;
        }

        if (result.IsFailure)
        {
            RevertPlanSpaceGroup(moving_space);
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return false;
        }

        var viewed_space_id = SelectedSpace?.Id;
        await RefreshTreeAsync(cancellation_token);
        if (viewed_space_id is Guid viewed_id)
        {
            await SelectSpaceByIdInternalAsync(
                viewed_id,
                preserve_item: true,
                cancellation_token,
                preserve_plan_history: true);
        }

        var moved_space = PlanSpaces.FirstOrDefault(candidate => candidate.Id == moving_space.Id);
        if (moved_space is null)
        {
            StatusMessage = "El espacio se movió, pero ya no está en el nivel actual.";
            return true;
        }

        SelectPlanSpace(moved_space);
        var after = moved_space.CommittedLayout;
        if (before != after)
        {
            _plan_history.Record(new PlanLayoutCommand(
                before,
                after,
                ApplyPlanLayoutSnapshotAsync,
                $"mover «{moved_space.Name}» a «{new_parent.Name}»"));
            RaisePlanHistoryChanged();
        }

        await RefreshContentRowsAsync(moved_space.Id, cancellation_token);
        StatusMessage =
            $"Espacio «{moved_space.Name}» movido dentro de «{new_parent.Name}».";
        return true;
    }

    private bool HasAncestor(PlanSpaceViewModel candidate, HashSet<Guid> ancestor_ids)
    {
        var visited = new HashSet<Guid>();
        var parent_id = candidate.ParentId;
        while (parent_id is Guid id && visited.Add(id))
        {
            if (ancestor_ids.Contains(id))
            {
                return true;
            }

            parent_id = PlanSpaces.FirstOrDefault(space => space.Id == id)?.ParentId;
        }

        return false;
    }

    public Task EditPlanSpaceAsync(PlanSpaceViewModel plan_space, CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        return EditSpaceByIdAsync(plan_space.Id, cancellation_token);
    }

    public Task AddSubspaceToPlanSpaceAsync(PlanSpaceViewModel plan_space, CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(plan_space);

        // El subespacio se crea dentro del espacio elegido, pero el plano sigue
        // mostrando el nivel actual: crear no debe cambiar el enfoque.
        var viewed_space_id = SelectedSpace?.Id;
        return AddSpaceAsync(
            new SpaceParent(plan_space.Id, plan_space.Name, plan_space.Type),
            viewed_space_id,
            cancellation_token);
    }

    public Task AddItemToPlanSpaceAsync(PlanSpaceViewModel plan_space, CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        return AddItemToSpaceAsync(plan_space.Id);
    }

    public Task DeletePlanSpaceAsync(PlanSpaceViewModel plan_space, CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        return DeleteSpaceByIdAsync(plan_space.Id, cancellation_token);
    }

    public Task<Guid?> DuplicatePlanSpaceAsync(PlanSpaceViewModel plan_space, CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        return DuplicateSpaceAsync(plan_space.Id, cancellation_token);
    }

    /// <summary>
    /// Edita un espacio cualquiera (también un sub mueble de la escena 3D) sin
    /// cambiar el nivel que muestra el plano.
    /// </summary>
    public async Task EditSpaceByIdAsync(Guid space_id, CancellationToken cancellation_token = default)
    {
        if (await LoadSpaceForActionAsync(space_id, cancellation_token) is { } space)
        {
            await EditSpaceAsync(space, SelectedSpace?.Id ?? space_id);
        }
    }

    /// <summary>Crea un subespacio dentro del espacio indicado sin cambiar el enfoque.</summary>
    public async Task AddSubspaceToSpaceAsync(Guid space_id, CancellationToken cancellation_token = default)
    {
        if (await LoadSpaceForActionAsync(space_id, cancellation_token) is { } space)
        {
            await AddSpaceAsync(
                new SpaceParent(space.Id, space.Name, space.Type),
                SelectedSpace?.Id,
                cancellation_token);
        }
    }

    /// <summary>Agrega un artículo al espacio indicado sin abrir su interior.</summary>
    public Task AddItemToSpaceAsync(Guid space_id) => AddItemAsync(space_id);

    /// <summary>Elimina el espacio indicado y recarga el plano principal.</summary>
    public async Task DeleteSpaceByIdAsync(Guid space_id, CancellationToken cancellation_token = default)
    {
        if (await LoadSpaceForActionAsync(space_id, cancellation_token) is { } space)
        {
            await DeleteSpaceAsync(space);
        }
    }

    /// <summary>
    /// Duplica un espacio con sus subespacios, sin artículos, después de pedir
    /// el nombre de la copia. La copia queda junto al original, donde haya
    /// lugar, y queda seleccionada. Devuelve su id o <c>null</c> si se canceló.
    /// </summary>
    public async Task<Guid?> DuplicateSpaceAsync(Guid space_id, CancellationToken cancellation_token = default)
    {
        if (await LoadSpaceForActionAsync(space_id, cancellation_token) is not { } space)
        {
            return null;
        }

        if (space.ParentId is null)
        {
            StatusMessage = "El hogar no se puede duplicar.";
            return null;
        }

        var name = _dialog_service.PromptText(
            "Duplicar espacio",
            $"Nombre de la copia de «{space.Name}». Se copian los subespacios, pero no los artículos.",
            $"{space.Name} (copia)");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        Result<Guid> result;
        try
        {
            result = await _inventory_service.DuplicateSpaceAsync(
                new DuplicateSpaceCommand(space.Id, name.Trim()),
                cancellation_token);
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
            return null;
        }

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return null;
        }

        var viewed_space_id = SelectedSpace?.Id;
        await RefreshTreeAsync(cancellation_token);
        if (viewed_space_id is Guid current_space_id)
        {
            await SelectSpaceByIdInternalAsync(current_space_id, preserve_item: true, cancellation_token);
        }

        await SelectSharedSpaceAsync(result.Value, cancellation_token);
        StatusMessage = $"Espacio «{name.Trim()}» creado como copia de «{space.Name}».";
        return result.Value;
    }

    private async Task<SpaceDto?> LoadSpaceForActionAsync(Guid space_id, CancellationToken cancellation_token)
    {
        var result = await _inventory_service.GetSpaceContentsAsync(space_id, cancellation_token);
        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return null;
        }

        return result.Value!.Space;
    }

    /// <summary>
    /// Pega la posición propuesta al borde del vecino más cercano para que los
    /// espacios queden unidos. Se usa al arrastrar y al crear desde el plano.
    /// </summary>
    public (decimal X, decimal Z) SnapPlanPosition(
        PlanSpaceViewModel moving_space,
        decimal position_x_centimeters,
        decimal position_z_centimeters)
    {
        ArgumentNullException.ThrowIfNull(moving_space);

        var neighbors = PlanSpaces
            .Where(candidate => candidate.Id != moving_space.Id && !candidate.IsNested)
            .Select(candidate => new PlanNeighborRect(
                candidate.PositionX,
                candidate.PositionZ,
                candidate.WidthCentimeters,
                candidate.DepthCentimeters));

        return PlanSnapCalculator.SnapToNeighbors(
            position_x_centimeters,
            position_z_centimeters,
            moving_space.WidthCentimeters,
            moving_space.DepthCentimeters,
            neighbors);
    }

    /// <summary>
    /// Crea un espacio dentro del espacio actual en la posición del plano donde
    /// se hizo clic derecho. La posición se pega a los vecinos antes de abrir
    /// el editor.
    /// </summary>
    public async Task<Guid?> AddPlanSpaceAtAsync(
        decimal position_x_centimeters,
        decimal position_z_centimeters,
        SpaceShapeKind shape_kind)
    {
        var parent_space = SelectedSpace;
        var allowed_types = SpaceOptionsBuilder.GetAllowedChildTypes(parent_space?.Type);
        if (allowed_types.Count == 0)
        {
            _dialog_service.ShowError("Este espacio no admite subespacios. Selecciona otro espacio.");
            return null;
        }

        var (width, height, depth) = SpaceOptionsBuilder.SuggestDimensions(allowed_types[0]);
        var (position_x, position_z) = PlanSnapCalculator.SnapToNeighbors(
            Math.Max(0, position_x_centimeters),
            Math.Max(0, position_z_centimeters),
            width,
            depth,
            PlanSpaces
                .Where(candidate => !candidate.IsNested)
                .Select(candidate => new PlanNeighborRect(
                    candidate.PositionX,
                    candidate.PositionZ,
                    candidate.WidthCentimeters,
                    candidate.DepthCentimeters)));

        var sibling_count = parent_space is null
            ? _space_tree_data.Count
            : _space_index.TryGetValue(parent_space.Id, out var parent_node)
                ? parent_node.Children.Count
                : 0;

        var editor_result = _dialog_service.ShowSpaceEditor(new SpaceEditorContext(
            allowed_types,
            allowed_types[0],
            parent_space?.Id,
            parent_space?.Name ?? "Raíz",
            sibling_count,
            SuggestedPositionX: position_x,
            SuggestedPositionZ: position_z,
            SuggestedShapeKind: shape_kind));
        if (editor_result is null)
        {
            return null;
        }

        return await CreateSpaceFromEditorAsync(editor_result, parent_space?.Id);
    }

    /// <summary>
    /// Crea un espacio con la geometría dibujada en el plano y abre el editor
    /// para poner el nombre y ajustar las medidas.
    /// </summary>
    public async Task<Guid?> AddPlanSpaceWithGeometryAsync(
        SpaceShapeKind shape_kind,
        decimal position_x_centimeters,
        decimal position_z_centimeters,
        decimal width_centimeters,
        decimal depth_centimeters,
        string shape_points)
    {
        var viewed = GetViewedSpace();
        var allowed_types = SpaceOptionsBuilder.GetAllowedChildTypes(
            viewed?.Type ?? SelectedSpace?.Type);
        if (allowed_types.Count == 0)
        {
            _dialog_service.ShowError("Este espacio no admite subespacios. Selecciona otro espacio.");
            return null;
        }

        var (_, height, _) = SpaceOptionsBuilder.SuggestDimensions(allowed_types[0]);
        var sibling_count = viewed is null
            ? _space_tree_data.Count
            : _space_index.TryGetValue(viewed.Id, out var viewed_node)
                ? viewed_node.Children.Count
                : 0;
        var editor_result = _dialog_service.ShowSpaceEditor(new SpaceEditorContext(
            allowed_types,
            allowed_types[0],
            viewed?.Id ?? SelectedSpace?.Id,
            viewed?.Name ?? SelectedSpace?.Name ?? "Raíz",
            sibling_count,
            SuggestedPositionX: position_x_centimeters,
            SuggestedPositionZ: position_z_centimeters,
            SuggestedShapeKind: shape_kind,
            SuggestedWidth: width_centimeters,
            SuggestedHeight: height,
            SuggestedDepth: depth_centimeters,
            SuggestedShapePoints: shape_points));
        if (editor_result is null)
        {
            return null;
        }

        return await CreateSpaceFromEditorAsync(editor_result, _plan_view_space_id);
    }

    /// <summary>Indica que hay un espacio en borrador esperando confirmación.</summary>
    public bool IsSpaceDraftActive => _space_draft_shape is not null;

    /// <summary>
    /// Inicia el dibujo de un rectángulo u óvalo. El tamaño se define
    /// arrastrando y el editor se abre al soltar el botón.
    /// </summary>
    public void BeginSpaceDraftAt(
        double pointer_x,
        double pointer_y,
        SpaceShapeKind shape_kind)
    {
        if (shape_kind == SpaceShapeKind.Polygon)
        {
            return;
        }

        CancelSpaceDraft();
        _space_draft_shape = shape_kind;
        _space_draft_start = new Point(pointer_x, pointer_y);
        _space_draft_current = _space_draft_start;
        _space_draft_points.Clear();
        _space_draft_points.Add(_space_draft_start);
        UpdateSpaceDraftPreview();
    }

    /// <summary>Actualiza la figura mientras el puntero se mueve.</summary>
    public void UpdateSpaceDraftAt(double pointer_x, double pointer_y)
    {
        if (_space_draft_shape is null)
        {
            return;
        }

        _space_draft_current = new Point(pointer_x, pointer_y);
        UpdateSpaceDraftPreview();
    }

    /// <summary>
    /// Cierra el rectángulo u óvalo y abre el editor para ponerle nombre.
    /// </summary>
    public async Task<Guid?> CompleteSpaceDraftAtAsync(
        double pointer_x,
        double pointer_y)
    {
        if (_space_draft_shape is not { } shape_kind
            || shape_kind == SpaceShapeKind.Polygon)
        {
            return null;
        }

        _space_draft_current = new Point(pointer_x, pointer_y);
        UpdateSpaceDraftPreview();
        if (!_is_space_draft_valid)
        {
            CancelSpaceDraft();
            SpaceDraftHint = "Arrastra para definir un tamaño mayor.";
            return null;
        }

        var rect = NormalizeDraftRect();
        var position_x = PlanLayoutCalculator.ToCentimeters(
            rect.X,
            PlanScale,
            _plan_origin_x);
        var position_z = PlanLayoutCalculator.ToCentimeters(
            rect.Y,
            PlanScale,
            _plan_origin_y);
        var width = (decimal)(rect.Width / PlanScale);
        var depth = (decimal)(rect.Height / PlanScale);
        CancelSpaceDraft();
        return await AddPlanSpaceWithGeometryAsync(
            shape_kind,
            position_x,
            position_z,
            width,
            depth,
            string.Empty);
    }

    /// <summary>
    /// Agrega un vértice al polígono. Si el clic cae sobre el primero y ya hay
    /// tres puntos, cierra la figura y abre el editor.
    /// </summary>
    public async Task<Guid?> AddPolygonDraftPointAtAsync(
        double pointer_x,
        double pointer_y)
    {
        var point = new Point(pointer_x, pointer_y);
        if (_space_draft_shape != SpaceShapeKind.Polygon)
        {
            CancelSpaceDraft();
            _space_draft_shape = SpaceShapeKind.Polygon;
            _space_draft_start = point;
            _space_draft_current = point;
            _space_draft_points.Clear();
            _space_draft_points.Add(point);
            UpdateSpaceDraftPreview();
            return null;
        }

        if (IsNearFirstPolygonPoint(point))
        {
            return await CompletePolygonDraftAsync();
        }

        _space_draft_points.Add(point);
        _space_draft_current = point;
        UpdateSpaceDraftPreview();
        return null;
    }

    /// <summary>Cierra el polígono actual y abre el editor del espacio.</summary>
    public async Task<Guid?> CompletePolygonDraftAsync()
    {
        if (_space_draft_shape != SpaceShapeKind.Polygon
            || _space_draft_points.Count < SpaceShape.minimum_points)
        {
            return null;
        }

        var points = _space_draft_points.ToList();
        var min_x = points.Min(point => point.X);
        var min_z = points.Min(point => point.Y);
        var max_x = points.Max(point => point.X);
        var max_z = points.Max(point => point.Y);
        var width_pixels = max_x - min_x;
        var depth_pixels = max_z - min_z;
        if (width_pixels < 2
            || depth_pixels < 2
            || CalculatePixelPolygonArea(points) < 4)
        {
            CancelSpaceDraft();
            SpaceDraftHint = "El polígono es demasiado pequeño.";
            return null;
        }

        var position_x = PlanLayoutCalculator.ToCentimeters(
            min_x,
            PlanScale,
            _plan_origin_x);
        var position_z = PlanLayoutCalculator.ToCentimeters(
            min_z,
            PlanScale,
            _plan_origin_y);
        var width = (decimal)(width_pixels / PlanScale);
        var depth = (decimal)(depth_pixels / PlanScale);
        var shape_points = BuildNormalizedPolygon(points, min_x, min_z, width_pixels, depth_pixels);
        CancelSpaceDraft();
        return await AddPlanSpaceWithGeometryAsync(
            SpaceShapeKind.Polygon,
            position_x,
            position_z,
            width,
            depth,
            shape_points);
    }

    /// <summary>Descarta el espacio en borrador sin crear nada.</summary>
    public void CancelSpaceDraft()
    {
        _space_draft_shape = null;
        _space_draft_points.Clear();
        HasSpaceDraft = false;
        SpaceDraftGeometry = Geometry.Empty;
        IsSpaceDraftValid = false;
        SpaceDraftLabel = string.Empty;
        SpaceDraftLabelX = 0;
        SpaceDraftLabelY = 0;
        SpaceDraftHint = string.Empty;
    }

    private void UpdateSpaceDraftPreview()
    {
        if (_space_draft_shape is not { } shape_kind)
        {
            return;
        }

        if (shape_kind == SpaceShapeKind.Polygon)
        {
            var preview_points = new List<Point>(_space_draft_points);
            if (preview_points.Count == 0
                || (preview_points[^1] - _space_draft_current).Length > 0.5)
            {
                preview_points.Add(_space_draft_current);
            }

            var closed = _space_draft_points.Count >= SpaceShape.minimum_points;
            SpaceDraftGeometry = BuildPolygonDraftGeometry(preview_points, closed);
            var bounds = SpaceDraftGeometry.Bounds;
            SpaceDraftLabel = $"{_space_draft_points.Count} punto(s)";
            SpaceDraftLabelX = bounds.X + (bounds.Width / 2) - 48;
            SpaceDraftLabelY = Math.Max(0, bounds.Y - 30);
            IsSpaceDraftValid = _space_draft_points.Count >= SpaceShape.minimum_points
                && CalculatePixelPolygonArea(_space_draft_points) >= 4;
            HasSpaceDraft = true;
            SpaceDraftHint = IsSpaceDraftValid
                ? "Doble clic o clic en el primer punto para cerrar el polígono; Esc cancela."
                : "Haz clic para agregar al menos tres vértices; Esc cancela.";
            return;
        }

        var rect = NormalizeDraftRect();
        Geometry geometry = shape_kind == SpaceShapeKind.Ellipse
            ? new EllipseGeometry(rect)
            : new RectangleGeometry(rect);
        geometry.Freeze();
        SpaceDraftGeometry = geometry;
        var width_centimeters = rect.Width / PlanScale;
        var depth_centimeters = rect.Height / PlanScale;
        SpaceDraftLabel =
            $"{width_centimeters.ToString("0.#", CultureInfo.CurrentCulture)} × "
            + $"{depth_centimeters.ToString("0.#", CultureInfo.CurrentCulture)} cm";
        SpaceDraftLabelX = rect.X + (rect.Width / 2) - 48;
        SpaceDraftLabelY = Math.Max(0, rect.Y - 30);
        IsSpaceDraftValid = width_centimeters >= 10 && depth_centimeters >= 10;
        HasSpaceDraft = true;
        SpaceDraftHint = IsSpaceDraftValid
            ? "Suelta el botón o haz clic en la esquina opuesta para crear el espacio y ponerle nombre."
            : "Arrastra o haz clic en la esquina opuesta para definir el tamaño; Esc cancela.";
    }

    private Rect NormalizeDraftRect()
    {
        var left = Math.Min(_space_draft_start.X, _space_draft_current.X);
        var top = Math.Min(_space_draft_start.Y, _space_draft_current.Y);
        return new Rect(
            left,
            top,
            Math.Abs(_space_draft_current.X - _space_draft_start.X),
            Math.Abs(_space_draft_current.Y - _space_draft_start.Y));
    }

    private bool IsNearFirstPolygonPoint(Point point) =>
        _space_draft_points.Count >= SpaceShape.minimum_points
        && (point - _space_draft_points[0]).Length <= 14;

    private static Geometry BuildPolygonDraftGeometry(
        IReadOnlyList<Point> points,
        bool closed)
    {
        if (points.Count == 0)
        {
            return Geometry.Empty;
        }

        var figure = new PathFigure
        {
            StartPoint = points[0],
            IsClosed = closed,
            IsFilled = closed
        };
        for (var index = 1; index < points.Count; index++)
        {
            figure.Segments.Add(new LineSegment(points[index], isStroked: true));
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    private static double CalculatePixelPolygonArea(IReadOnlyList<Point> points)
    {
        var area = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            var next = points[(index + 1) % points.Count];
            area += (points[index].X * next.Y) - (next.X * points[index].Y);
        }

        return Math.Abs(area) / 2;
    }

    private static string BuildNormalizedPolygon(
        IReadOnlyList<Point> points,
        double min_x,
        double min_z,
        double width,
        double depth)
    {
        var coordinates = points.Select(point =>
        {
            var x = Math.Clamp((point.X - min_x) / width, 0, 1);
            var z = Math.Clamp((point.Y - min_z) / depth, 0, 1);
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{Math.Round(x, 4)},{Math.Round(z, 4)}");
        });
        return string.Join(';', coordinates);
    }

    /// <summary>
    /// Amplía el lienzo mientras se arrastra un espacio para que no quede fuera
    /// del área visible. No encoge el lienzo durante el movimiento.
    /// </summary>
    public void EnsurePlanCanvasFits()
    {
        UpdatePlanOrigin();
        foreach (var plan_space in PlanSpaces)
        {
            plan_space.ApplyScale(PlanScale, _plan_origin_x, _plan_origin_y);
        }

        var (canvas_width, canvas_height) = PlanLayoutCalculator.CalculateCanvasSize(
            BuildPlanRectangles(),
            _plan_origin_x,
            _plan_origin_y);
        var width = Math.Max(600, canvas_width);
        var height = Math.Max(360, canvas_height);
        if (width <= PlanCanvasWidth && height <= PlanCanvasHeight)
        {
            return;
        }

        PlanCanvasWidth = Math.Max(width, PlanCanvasWidth);
        PlanCanvasHeight = Math.Max(height, PlanCanvasHeight);
        UpdatePlanGrid();
    }

    /// <summary>
    /// Guarda la nueva posición del espacio arrastrado, convirtiendo los
    /// centímetros del plano a las unidades del dominio. Si el guardado falla,
    /// devuelve el espacio a su última posición confirmada.
    /// </summary>
    /// <summary>
    /// Persiste una transformación hecha en la escena 3D. Las posiciones de la
    /// escena son relativas al espacio visible; el dominio guarda la posición
    /// relativa al padre de cada espacio.
    /// </summary>
    public async Task<bool> UpdateScene3DSpaceAsync(
        Scene3DSpaceTransform transform,
        CancellationToken cancellation_token = default,
        bool record_history = true)
    {
        ArgumentNullException.ThrowIfNull(transform);
        if (_scene_3d_viewed_space_id is not Guid viewed_space_id
            || _scene_3d_layout.FirstOrDefault(item => item.Id == viewed_space_id) is not { } viewed
            || _scene_3d_layout.FirstOrDefault(item => item.Id == transform.SpaceId) is not { } space)
        {
            StatusMessage = "No se pudo actualizar el espacio: ya no pertenece a la escena 3D visible.";
            return false;
        }

        var parent = space.ParentId is Guid parent_id
            ? _scene_3d_layout.FirstOrDefault(item => item.Id == parent_id)
            : null;
        if (space.ParentId is not null && parent is null)
        {
            StatusMessage = "No se pudo actualizar el espacio porque no se encontró su contenedor.";
            return false;
        }

        var previous_transform = new Scene3DSpaceTransform(
            space.Id,
            space.AbsoluteX - viewed.AbsoluteX,
            space.AbsoluteY - viewed.AbsoluteY,
            space.AbsoluteZ - viewed.AbsoluteZ,
            space.Width,
            space.Height,
            space.Depth,
            space.RotationYDegrees);
        var absolute_x = viewed.AbsoluteX + transform.PositionX;
        var absolute_y = viewed.AbsoluteY + transform.PositionY;
        var absolute_z = viewed.AbsoluteZ + transform.PositionZ;
        var position_x = Math.Max(0, absolute_x - (parent?.AbsoluteX ?? 0));
        var position_y = Math.Max(0, absolute_y - (parent?.AbsoluteY ?? 0));
        var position_z = Math.Max(0, absolute_z - (parent?.AbsoluteZ ?? 0));
        var plan_space = PlanSpaces.FirstOrDefault(candidate => candidate.Id == space.Id);
        long? version = plan_space is { IsNested: false } ? plan_space.Version : null;

        Result<long> result;
        try
        {
            result = await _inventory_service.UpdateSpaceAsync(new UpdateSpaceCommand(
                space.Id,
                space.Name,
                PositionX: Math.Round(position_x, 2),
                PositionY: Math.Round(position_y, 2),
                PositionZ: Math.Round(position_z, 2),
                Width: Math.Round(transform.Width, 2),
                Height: Math.Round(transform.Height, 2),
                Depth: Math.Round(transform.Depth, 2),
                RotationYDegrees: transform.RotationYDegrees ?? space.RotationYDegrees,
                ExpectedVersion: version),
                cancellation_token);
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
            return false;
        }

        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return false;
        }

        await ReloadPlanLevelAfterDoorAsync();
        if (record_history)
        {
            var committed_transform = transform with
            {
                RotationYDegrees = transform.RotationYDegrees ?? space.RotationYDegrees
            };
            if (previous_transform != committed_transform)
            {
                _plan_history.Record(new Scene3DSpaceHistoryCommand(
                    previous_transform,
                    committed_transform,
                    snapshot => UpdateScene3DSpaceAsync(
                        snapshot,
                        record_history: false),
                    $"«{space.Name}» editado en 3D"));
                RaisePlanHistoryChanged();
            }
        }

        StatusMessage = $"Espacio «{space.Name}» actualizado desde la vista 3D.";
        return true;
    }

    public Task<bool> MovePlanSpaceAsync(
        PlanSpaceViewModel plan_space,
        decimal position_x_centimeters,
        decimal position_z_centimeters,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        return SavePlanLayoutAsync(
            plan_space,
            position_x_centimeters,
            position_z_centimeters,
            plan_space.WidthCentimeters,
            plan_space.DepthCentimeters,
            plan_space.RotationYDegrees,
            $"movido a {DisplayText.ForQuantity(position_x_centimeters)} × {DisplayText.ForQuantity(position_z_centimeters)} cm",
            cancellation_token: cancellation_token);
    }

    /// <summary>
    /// Guarda el resultado de redimensionar con una esquina. La posición puede
    /// cambiar porque la esquina opuesta del rectángulo queda fija.
    /// </summary>
    public Task<bool> ResizePlanSpaceAsync(
        PlanSpaceViewModel plan_space,
        decimal position_x_centimeters,
        decimal position_z_centimeters,
        decimal width_centimeters,
        decimal depth_centimeters)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        return SavePlanLayoutAsync(
            plan_space,
            position_x_centimeters,
            position_z_centimeters,
            width_centimeters,
            depth_centimeters,
            plan_space.RotationYDegrees,
            $"redimensionado a {DisplayText.ForQuantity(width_centimeters)} × {DisplayText.ForQuantity(depth_centimeters)} cm");
    }

    /// <summary>
    /// Guarda el giro del espacio redondeado a los pasos del plano. Si tiene
    /// espacios contenidos, giran con él alrededor de su centro.
    /// </summary>
    public Task<bool> RotatePlanSpaceAsync(
        PlanSpaceViewModel plan_space,
        decimal rotation_y_degrees)
    {
        ArgumentNullException.ThrowIfNull(plan_space);

        var descendants = PlanSpaces
            .Where(candidate => candidate.IsNested && HasAncestor(candidate, [plan_space.Id]))
            .ToList();
        if (descendants.Count > 0)
        {
            return RotatePlanSpaceWithChildrenAsync(plan_space, rotation_y_degrees, descendants);
        }

        return SavePlanLayoutAsync(
            plan_space,
            plan_space.PositionX,
            plan_space.PositionZ,
            plan_space.WidthCentimeters,
            plan_space.DepthCentimeters,
            rotation_y_degrees,
            $"rotado a {DisplayText.ForQuantity(rotation_y_degrees)}°");
    }

    private async Task<bool> RotatePlanSpaceWithChildrenAsync(
        PlanSpaceViewModel plan_space,
        decimal rotation_y_degrees,
        IReadOnlyList<PlanSpaceViewModel> descendants)
    {
        var delta = PlanRotationCalculator.ShortestDelta(
            plan_space.RotationYDegrees,
            rotation_y_degrees);
        var center_x = plan_space.PositionX + (plan_space.WidthCentimeters / 2);
        var center_z = plan_space.PositionZ + (plan_space.DepthCentimeters / 2);
        var targets = new List<(PlanSpaceViewModel Space, decimal X, decimal Z, decimal Rotation)>
        {
            (plan_space, plan_space.PositionX, plan_space.PositionZ, rotation_y_degrees)
        };

        foreach (var descendant in descendants)
        {
            var descendant_center_x = descendant.PositionX + (descendant.WidthCentimeters / 2);
            var descendant_center_z = descendant.PositionZ + (descendant.DepthCentimeters / 2);
            var (rotated_x, rotated_z) = PlanRotationCalculator.RotatePoint(
                descendant_center_x,
                descendant_center_z,
                center_x,
                center_z,
                delta);
            targets.Add((
                descendant,
                rotated_x - (descendant.WidthCentimeters / 2),
                rotated_z - (descendant.DepthCentimeters / 2),
                PlanRotationCalculator.NormalizeAngle(descendant.RotationYDegrees + delta)));
        }

        var before = targets.Select(target => target.Space.CommittedLayout).ToList();
        foreach (var target in targets)
        {
            if (!await SavePlanLayoutAsync(
                    target.Space,
                    target.X,
                    target.Z,
                    target.Space.WidthCentimeters,
                    target.Space.DepthCentimeters,
                    target.Rotation,
                    "rotado con su contenido",
                    record_history: false))
            {
                foreach (var candidate in targets.Select(target => target.Space))
                {
                    candidate.RevertLayout();
                }

                return false;
            }
        }

        var changes = targets
            .Select((target, index) => new PlanLayoutChange(before[index], target.Space.CommittedLayout))
            .Where(change => change.Before != change.After)
            .ToList();
        if (changes.Count > 0)
        {
            _plan_history.Record(new PlanLayoutCommand(
                changes,
                ApplyPlanLayoutSnapshotAsync,
                $"girar «{plan_space.Name}» con su contenido"));
            RaisePlanHistoryChanged();
        }

        StatusMessage =
            $"Espacio «{plan_space.Name}» rotado a {DisplayText.ForQuantity(plan_space.RotationYDegrees)}° con {descendants.Count} espacio(s) contenido(s).";
        return true;
    }

    private async Task<bool> SavePlanLayoutAsync(
        PlanSpaceViewModel plan_space,
        decimal position_x_centimeters,
        decimal position_z_centimeters,
        decimal width_centimeters,
        decimal depth_centimeters,
        decimal rotation_y_degrees,
        string action_description,
        bool record_history = true,
        CancellationToken cancellation_token = default)
    {
        var previous_layout = plan_space.CommittedLayout;
        Result<long> result;
        var persisted_position_x = position_x_centimeters;
        var persisted_position_z = position_z_centimeters;
        if (plan_space.IsNested
            && plan_space.ParentId is Guid parent_id
            && PlanSpaces.FirstOrDefault(candidate => candidate.Id == parent_id) is { } parent)
        {
            persisted_position_x -= parent.PositionX;
            persisted_position_z -= parent.PositionZ;
        }

        try
        {
            result = await _inventory_service.UpdateSpaceAsync(new UpdateSpaceCommand(
                plan_space.Id,
                plan_space.Name,
                PositionX: Math.Round(persisted_position_x, 2),
                PositionZ: Math.Round(persisted_position_z, 2),
                Width: Math.Round(width_centimeters, 2),
                Depth: Math.Round(depth_centimeters, 2),
                RotationYDegrees: rotation_y_degrees,
                ExpectedVersion: plan_space.IsNested ? null : plan_space.Version),
                cancellation_token);
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
            plan_space.RevertLayout();
            return false;
        }

        if (result.IsFailure)
        {
            plan_space.RevertLayout();
            StatusMessage = result.Error!.Message;
            return false;
        }

        plan_space.ApplyVersion(result.Value);
        plan_space.ApplyLayout(
            position_x_centimeters,
            position_z_centimeters,
            width_centimeters,
            depth_centimeters,
            rotation_y_degrees);
        plan_space.MarkLayoutCommitted();
        ApplyPlanScale();
        StatusMessage = $"Espacio «{plan_space.Name}» {action_description}.";

        if (record_history)
        {
            var current_layout = plan_space.CommittedLayout;
            if (previous_layout != current_layout)
            {
                _plan_history.Record(new PlanLayoutCommand(
                    previous_layout,
                    current_layout,
                    ApplyPlanLayoutSnapshotAsync,
                    $"«{plan_space.Name}» {action_description}"));
                RaisePlanHistoryChanged();
            }
        }

        return true;
    }

    private async Task UndoPlanAsync()
    {
        var description = _plan_history.UndoDescription;
        if (await _plan_history.UndoAsync())
        {
            RaisePlanHistoryChanged();
            StatusMessage = $"Deshecho: {description}. {StatusMessage}";
        }
    }

    private async Task RedoPlanAsync()
    {
        var description = _plan_history.RedoDescription;
        if (await _plan_history.RedoAsync())
        {
            RaisePlanHistoryChanged();
            StatusMessage = $"Rehecho: {description}. {StatusMessage}";
        }
    }

    /// <summary>
    /// Aplica un diseño guardado desde la pila de deshacer o rehacer, sin
    /// volver a registrar el cambio en el historial. Si cambió el padre, primero
    /// reparenta con la posición restaurada y recarga el plano.
    /// </summary>
    private async Task<bool> ApplyPlanLayoutSnapshotAsync(PlanLayoutSnapshot snapshot)
    {
        var plan_space = PlanSpaces.FirstOrDefault(candidate => candidate.Id == snapshot.SpaceId);
        if (plan_space is null)
        {
            StatusMessage = "El espacio ya no está en el nivel actual.";
            return false;
        }

        if (plan_space.ParentId != snapshot.ParentId)
        {
            var new_parent = snapshot.ParentId is Guid parent_id
                ? PlanSpaces.FirstOrDefault(candidate => candidate.Id == parent_id)
                : null;
            var target_x = snapshot.PositionX - (new_parent?.PositionX ?? 0);
            var target_z = snapshot.PositionZ - (new_parent?.PositionZ ?? 0);
            var move_result = await _inventory_service.MoveSpaceAsync(new MoveSpaceCommand(
                plan_space.Id,
                snapshot.ParentId,
                plan_space.IsNested ? null : plan_space.Version,
                target_x,
                target_z));
            if (move_result.IsFailure)
            {
                StatusMessage = move_result.Error!.Message;
                return false;
            }

            var viewed_space_id = SelectedSpace?.Id;
            await RefreshTreeAsync();
            if (viewed_space_id is Guid viewed_id)
            {
                await SelectSpaceByIdInternalAsync(
                    viewed_id,
                    preserve_item: true,
                    preserve_plan_history: true);
            }

            plan_space = PlanSpaces.FirstOrDefault(candidate => candidate.Id == snapshot.SpaceId);
            if (plan_space is null)
            {
                StatusMessage = "El espacio ya no está en el nivel actual.";
                return false;
            }

            // La posición definitiva puede haber cambiado para no invadir a un
            // vecino; se usa la que quedó guardada al reparentar.
            return await SavePlanLayoutAsync(
                plan_space,
                plan_space.PositionX,
                plan_space.PositionZ,
                snapshot.Width,
                snapshot.Depth,
                snapshot.RotationYDegrees,
                $"restaurado a {DisplayText.ForQuantity(plan_space.PositionX)} × {DisplayText.ForQuantity(plan_space.PositionZ)} cm",
                record_history: false);
        }

        return await SavePlanLayoutAsync(
            plan_space,
            snapshot.PositionX,
            snapshot.PositionZ,
            snapshot.Width,
            snapshot.Depth,
            snapshot.RotationYDegrees,
            $"restaurado a {DisplayText.ForQuantity(snapshot.PositionX)} × {DisplayText.ForQuantity(snapshot.PositionZ)} cm",
            record_history: false);
    }

    private void RaisePlanHistoryChanged()
    {
        UndoPlanCommand.RaiseCanExecuteChanged();
        RedoPlanCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(UndoPlanToolTip));
        OnPropertyChanged(nameof(RedoPlanToolTip));
    }

    private void ApplyPlanScale()
    {
        UpdatePlanOrigin();
        foreach (var plan_space in PlanSpaces)
        {
            plan_space.ApplyScale(PlanScale, _plan_origin_x, _plan_origin_y);
        }

        RebuildPlanBoundaries();
        RebuildPlanOpenings();
        UpdateViewedDoorInvalidArea();
        ClearDoorPlacementPreview();
        ClearWallPlacementPreview();
        UpdateWallStartMarker();
        UpdatePlanCanvasSize();
        RaisePlanContainerChanged();
    }

    /// <summary>
    /// Recalcula las paredes del espacio visto con el zoom y el origen vigentes.
    /// Las paredes se guardan en coordenadas locales, así que comparten el
    /// sistema de los subespacios que dibuja el plano.
    /// </summary>
    private void RebuildPlanOpenings()
    {
        PlanWalls.Clear();
        PlanDoors.Clear();
        PlanWallHandles.Clear();

        var viewed = _plan_layout.FirstOrDefault(item => item.Id == _plan_view_space_id);
        var walls = _wall_edit_preview ?? viewed?.Walls ?? [];
        if (viewed is null || walls.Count == 0)
        {
            if (_selected_plan_wall_index >= 0)
            {
                _selected_plan_wall_index = -1;
                RaisePlanWallSelectionProperties();
            }

            return;
        }

        var geometry = PlanOpeningsBuilder.Build(
            walls,
            PlanScale,
            _plan_origin_x,
            _plan_origin_y,
            viewed.Color,
            _selected_plan_wall_index);

        foreach (var wall in geometry.Walls)
        {
            PlanWalls.Add(wall);
        }

        foreach (var door in geometry.Doors)
        {
            PlanDoors.Add(door);
        }

        if (_selected_plan_wall_index < 0 || _selected_plan_wall_index >= walls.Count)
        {
            if (_selected_plan_wall_index >= 0)
            {
                _selected_plan_wall_index = -1;
                RaisePlanWallSelectionProperties();
            }

            return;
        }

        var selected_wall = walls[_selected_plan_wall_index];
        AddPlanWallHandle(selected_wall.StartX, selected_wall.StartZ, _selected_plan_wall_index, is_start: true);
        AddPlanWallHandle(selected_wall.EndX, selected_wall.EndZ, _selected_plan_wall_index, is_start: false);
    }

    public void SelectPlanWall(int wall_index)
    {
        if (wall_index < 0 || wall_index >= GetViewedWalls().Count)
        {
            return;
        }

        ClearSelectedItemDetail();
        foreach (var candidate in PlanSpaces)
        {
            candidate.IsSelected = false;
        }

        SelectedPlanSpace = null;
        SetScene3DSelection(null);
        SelectedDetailSpace = null;
        _selected_plan_wall_index = wall_index;
        RebuildPlanOpenings();
        RaisePlanWallSelectionProperties();
    }

    public void BeginPlanWallEndpointEdit(int wall_index, bool is_start)
    {
        var walls = GetViewedWalls();
        if (wall_index < 0 || wall_index >= walls.Count)
        {
            return;
        }

        _selected_plan_wall_index = wall_index;
        _wall_edit_original = walls.ToList();
        _wall_edit_preview = walls.ToList();
        _wall_edit_is_start = is_start;
        RebuildPlanOpenings();
    }

    public void PreviewPlanWallEndpoint(double pointer_x, double pointer_y)
    {
        if (_wall_edit_original is not { } original
            || _wall_edit_preview is not { } preview
            || _selected_plan_wall_index < 0)
        {
            return;
        }

        var other_walls = original
            .Where((_, index) => index != _selected_plan_wall_index)
            .ToList();
        var point = PlanWallPlacementCalculator.ResolvePoint(
            pointer_x,
            pointer_y,
            other_walls,
            PlanScale,
            _plan_origin_x,
            _plan_origin_y);
        var changed = original[_selected_plan_wall_index] with
        {
            StartX = _wall_edit_is_start ? point.X : original[_selected_plan_wall_index].StartX,
            StartZ = _wall_edit_is_start ? point.Z : original[_selected_plan_wall_index].StartZ,
            EndX = _wall_edit_is_start ? original[_selected_plan_wall_index].EndX : point.X,
            EndZ = _wall_edit_is_start ? original[_selected_plan_wall_index].EndZ : point.Z
        };
        var updated = preview.ToList();
        updated[_selected_plan_wall_index] = changed;
        _wall_edit_preview = updated;
        RebuildPlanOpenings();
    }

    public async Task CommitPlanWallEndpointEditAsync()
    {
        if (_wall_edit_original is not { } original
            || _wall_edit_preview is not { } preview
            || _selected_plan_wall_index < 0
            || _plan_view_space_id is not Guid space_id)
        {
            CancelPlanWallEndpointEdit();
            return;
        }

        _wall_edit_original = null;
        _wall_edit_preview = null;
        var before = ToWallInputs(original);
        var after = ToWallInputs(preview);
        var original_wall = original[_selected_plan_wall_index];
        var preview_wall = preview[_selected_plan_wall_index];
        if (original_wall.StartX == preview_wall.StartX
            && original_wall.StartZ == preview_wall.StartZ
            && original_wall.EndX == preview_wall.EndX
            && original_wall.EndZ == preview_wall.EndZ)
        {
            RebuildPlanOpenings();
            return;
        }

        try
        {
            var saved = await SaveOpeningsChangeAsync(
                space_id,
                before,
                after,
                "Extremo de pared actualizado.");
            if (!saved)
            {
                RebuildPlanOpenings();
            }
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
            RebuildPlanOpenings();
        }
    }

    public void CancelPlanWallEndpointEdit()
    {
        _wall_edit_original = null;
        _wall_edit_preview = null;
        RebuildPlanOpenings();
    }

    public async Task DeleteSelectedPlanWallAsync()
    {
        var viewed = GetViewedSpace();
        if (viewed is null
            || _selected_plan_wall_index < 0
            || _selected_plan_wall_index >= viewed.Walls.Count)
        {
            return;
        }

        var before = ToWallInputs(viewed.Walls);
        var after = before.ToList();
        after.RemoveAt(_selected_plan_wall_index);
        try
        {
            await SaveOpeningsChangeAsync(
                viewed.Id,
                before,
                after,
                "Pared eliminada.");
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
        }
    }

    public void ClearSelectedPlanWall()
    {
        ClearPlanWallSelection();
        if (SelectedDetailSpace is null)
        {
            SetCurrentSpaceAsDetailTarget();
        }
    }

    private void AddPlanWallHandle(decimal x, decimal z, int wall_index, bool is_start)
    {
        var (pixel_x, pixel_y) = PlanWallPlacementCalculator.ToPixels(
            x,
            z,
            PlanScale,
            _plan_origin_x,
            _plan_origin_y);
        PlanWallHandles.Add(new PlanWallHandle(
            pixel_x - 6,
            pixel_y - 6,
            wall_index,
            is_start));
    }

    /// <summary>
    /// El origen del lienzo incluye el margen y el espacio que necesita la
    /// rotación de las figuras. Así el plano nunca recorta un espacio girado.
    /// </summary>
    private void UpdatePlanOrigin()
    {
        var rotated_rectangles = PlanSpaces.Select(plan_space => new PlanPixelRect(
            0,
            0,
            (double)plan_space.WidthCentimeters * PlanScale,
            (double)plan_space.DepthCentimeters * PlanScale,
            plan_space.RotationAngle));
        var (padding_x, padding_y) = PlanLayoutCalculator.CalculateRotationPadding(rotated_rectangles);

        // Una pared puede empezar en coordenadas negativas del espacio; el
        // origen se corre para que esa parte no quede recortada.
        var wall_padding_x = 0.0;
        var wall_padding_y = 0.0;
        foreach (var wall in GetViewedWalls())
        {
            wall_padding_x = Math.Max(
                wall_padding_x,
                Math.Max(0, -(double)Math.Min(wall.StartX, wall.EndX) * PlanScale));
            wall_padding_y = Math.Max(
                wall_padding_y,
                Math.Max(0, -(double)Math.Min(wall.StartZ, wall.EndZ) * PlanScale));
        }

        _plan_origin_x = PlanLayoutCalculator.margin + padding_x + wall_padding_x;
        _plan_origin_y = PlanLayoutCalculator.margin + padding_y + wall_padding_y;
        OnPropertyChanged(nameof(PlanOriginX));
        OnPropertyChanged(nameof(PlanOriginY));
    }

    private SpaceLayoutItemDto? GetViewedSpace() =>
        _plan_layout.FirstOrDefault(item => item.Id == _plan_view_space_id);

    private IReadOnlyList<SpaceWallDto> GetViewedWalls() =>
        GetViewedSpace()?.Walls ?? [];

    /// <summary>
    /// Activa o desactiva el sombreado de las zonas no válidas de la
    /// herramienta de puertas. Solo se marcan las habitaciones del nivel;
    /// los espacios anidados (muebles y estantes) no son destinos.
    /// </summary>
    private void UpdateDoorToolMode(PlanToolKind tool)
    {
        var is_door = tool is PlanToolKind.Door or PlanToolKind.Opening;
        foreach (var plan_space in PlanSpaces)
        {
            plan_space.IsDoorPlacementTarget = false;
            plan_space.IsDoorPlacementInvalid = is_door && !plan_space.IsNested;
        }

        ClearDoorPlacementPreview();
        UpdateViewedDoorInvalidArea();
    }

    private void UpdateWallOpeningToolMode(PlanToolKind tool)
    {
        if (tool != PlanToolKind.Opening)
        {
            _wall_opening_start = null;
            HasWallOpeningStart = false;
        }
        else
        {
            DoorPlacementHint = "Haz clic en una pared para fijar el inicio de la abertura.";
        }
    }

    /// <summary>
    /// Al salir de la herramienta de paredes se descarta el inicio pendiente.
    /// Al entrar, el mensaje recuerda cómo se dibuja.
    /// </summary>
    private void UpdateWallToolMode(PlanToolKind tool)
    {
        if (tool != PlanToolKind.Wall)
        {
            ResetWallChain();
        }

        ClearWallPlacementPreview();
        WallPlacementHint = tool == PlanToolKind.Wall
            ? "Haz clic para fijar el inicio de la pared."
            : string.Empty;
    }

    /// <summary>
    /// Al salir de una herramienta de figura se descarta el borrador. Al entrar
    /// se explica cómo definir el tamaño o cerrar el polígono.
    /// </summary>
    private void UpdateSpaceToolMode(PlanToolKind tool)
    {
        var is_shape = tool.TryGetShapeKind(out var shape_kind);
        if (!is_shape || (_space_draft_shape is { } current && current != shape_kind))
        {
            CancelSpaceDraft();
        }

        if (is_shape && !_has_space_draft)
        {
            SpaceDraftHint = GetShapeToolHint(shape_kind);
        }
    }

    private static string GetShapeToolHint(SpaceShapeKind shape_kind) => shape_kind switch
    {
        SpaceShapeKind.Polygon =>
            "Haz clic para agregar vértices del polígono; doble clic o clic en el primero para cerrar.",
        SpaceShapeKind.Ellipse =>
            "Arrastra o haz clic en la esquina opuesta para dibujar el óvalo; Esc cancela.",
        _ => "Arrastra o haz clic en la esquina opuesta para dibujar el rectángulo; Esc cancela."
    };

    /// <summary>
    /// Marca en rojo el interior del espacio visto cuando tiene paredes
    /// visibles. Las puertas solo se colocan sobre sus bordes.
    /// </summary>
    private void UpdateViewedDoorInvalidArea()
    {
        var viewed = ActivePlanTool is PlanToolKind.Door or PlanToolKind.Opening
            ? _plan_layout.FirstOrDefault(item => item.Id == _plan_view_space_id)
            : null;

        if (viewed is null || viewed.Walls.Count == 0)
        {
            HasDoorInvalidArea = false;
            DoorInvalidAreaGeometry = Geometry.Empty;
            return;
        }

        DoorInvalidAreaGeometry = PlanShapeGeometryBuilder.Build(
            viewed.ShapeKind,
            viewed.ShapePoints,
            Math.Max(1, (double)viewed.Width * PlanScale),
            Math.Max(1, (double)viewed.Depth * PlanScale));
        HasDoorInvalidArea = true;
    }

    private List<PlanDoorRoom> BuildDoorRooms()
    {
        var rooms = PlanSpaces
            .Where(plan_space => !plan_space.IsNested)
            .Select(plan_space => new PlanDoorRoom(
                plan_space.Id,
                plan_space.Name,
                plan_space.Type,
                plan_space.PositionX,
                plan_space.PositionZ,
                plan_space.WidthCentimeters,
                plan_space.DepthCentimeters,
                plan_space.RotationYDegrees,
                plan_space.ShapeKind,
                plan_space.ShapePoints,
                plan_space.Walls))
            .ToList();

        // La habitación que se está viendo no forma parte de PlanSpaces, pero
        // sus paredes se dibujan sobre el origen del nivel y también admiten
        // puertas manuales.
        var viewed = _plan_layout.FirstOrDefault(item => item.Id == _plan_view_space_id);
        if (viewed is not null && viewed.Walls.Count > 0)
        {
            rooms.Add(new PlanDoorRoom(
                viewed.Id,
                viewed.Name,
                viewed.Type,
                0,
                0,
                viewed.Width,
                viewed.Depth,
                0,
                viewed.ShapeKind,
                viewed.ShapePoints,
                viewed.Walls));
        }

        return rooms;
    }

    /// <summary>
    /// Muestra la línea de vista previa y el mensaje de la puerta que se
    /// colocaría en el punto indicado del lienzo.
    /// </summary>
    public void PreviewDoorPlacementAt(double pointer_x, double pointer_y)
    {
        if (ActivePlanTool != PlanToolKind.Door)
        {
            return;
        }

        ApplyDoorPlacement(CalculateDoorPlacement(pointer_x, pointer_y));
    }

    /// <summary>Oculta la vista previa y deja de resaltar la pared apuntada.</summary>
    public void ClearDoorPlacementPreview()
    {
        HasDoorPreview = false;
        IsDoorPreviewValid = false;
        IsDoorPreviewRemoval = false;
        DoorPreviewX1 = 0;
        DoorPreviewY1 = 0;
        DoorPreviewX2 = 0;
        DoorPreviewY2 = 0;

        foreach (var plan_space in PlanSpaces)
        {
            plan_space.IsDoorPlacementTarget = false;
        }

        DoorPlacementHint = ActivePlanTool switch
        {
            PlanToolKind.Door => "Coloca una puerta en el borde o haz clic en una existente para quitarla.",
            PlanToolKind.Opening => _wall_opening_start is null
                ? "Haz clic en una pared para fijar el inicio de la abertura."
                : "Haz clic en el final de la abertura sobre la misma pared.",
            _ => string.Empty
        };
    }

    public void PreviewWallOpeningAt(double pointer_x, double pointer_y)
    {
        if (ActivePlanTool != PlanToolKind.Opening || _wall_opening_start is not { } start)
        {
            return;
        }

        ApplyWallOpeningPlacement(CalculateWallOpeningPlacement(start, pointer_x, pointer_y));
    }

    public void ClearWallOpeningPreview()
    {
        HasDoorPreview = false;
        IsDoorPreviewValid = false;
        foreach (var plan_space in PlanSpaces)
        {
            plan_space.IsDoorPlacementTarget = false;
        }

        if (ActivePlanTool == PlanToolKind.Opening)
        {
            DoorPlacementHint = _wall_opening_start is null
                ? "Haz clic en una pared para fijar el inicio de la abertura."
                : "Haz clic en el final de la abertura sobre la misma pared.";
        }
    }

    public async Task PlaceWallOpeningAtAsync(double pointer_x, double pointer_y)
    {
        if (ActivePlanTool != PlanToolKind.Opening || _is_placing_door)
        {
            return;
        }

        if (_wall_opening_start is null)
        {
            _wall_opening_start = PlanWallOpeningPlacementCalculator.ResolveEndpoint(
                pointer_x,
                pointer_y,
                BuildDoorRooms(),
                PlanScale,
                _plan_origin_x,
                _plan_origin_y);
            if (_wall_opening_start is null)
            {
                DoorPlacementHint = "El primer clic debe caer sobre una pared existente.";
                StatusMessage = DoorPlacementHint;
                return;
            }

            HasWallOpeningStart = true;
            WallOpeningStartMarkerX = _wall_opening_start.PixelX;
            WallOpeningStartMarkerY = _wall_opening_start.PixelY;
            DoorPlacementHint = "Inicio fijado. Haz clic en el final sobre la misma pared.";
            return;
        }

        var placement = CalculateWallOpeningPlacement(_wall_opening_start, pointer_x, pointer_y);
        ApplyWallOpeningPlacement(placement);
        if (!placement.IsValid || placement.Target is not { } target)
        {
            StatusMessage = placement.Hint;
            return;
        }

        var before = ToWallInputs(target.Room.Walls);
        var walls = before.ToList();
        var wall = walls[target.ExistingWallIndex];
        var opening = new SpaceDoorInput(
            target.DoorOffset,
            target.DoorWidth,
            target.DoorHeight,
            IsOpening: true);
        walls[target.ExistingWallIndex] = wall with
        {
            Doors = (wall.Doors ?? []).Append(opening).ToList()
        };

        _is_placing_door = true;
        try
        {
            if (await SaveOpeningsChangeAsync(
                    target.Room.SpaceId,
                    before,
                    walls,
                    $"Abertura creada en la pared de «{target.Room.Name}»."))
            {
                _wall_opening_start = null;
                HasWallOpeningStart = false;
                ClearDoorPlacementPreview();
                DoorPlacementHint = "Abertura creada. Haz dos clics en otra pared para continuar; Ctrl+Z deshace.";
            }
        }
        finally
        {
            _is_placing_door = false;
        }
    }

    public void CancelWallOpeningDraft()
    {
        _wall_opening_start = null;
        HasWallOpeningStart = false;
        ClearWallOpeningPreview();
    }

    private PlanWallOpeningPlacement CalculateWallOpeningPlacement(
        PlanWallOpeningEndpoint start,
        double pointer_x,
        double pointer_y) =>
        PlanWallOpeningPlacementCalculator.Calculate(
            start,
            pointer_x,
            pointer_y,
            PlanScale,
            _plan_origin_x,
            _plan_origin_y);

    private void ApplyWallOpeningPlacement(PlanWallOpeningPlacement placement)
    {
        DoorPreviewX1 = placement.Preview.X1;
        DoorPreviewY1 = placement.Preview.Y1;
        DoorPreviewX2 = placement.Preview.X2;
        DoorPreviewY2 = placement.Preview.Y2;
        IsDoorPreviewValid = placement.IsValid;
        IsDoorPreviewRemoval = false;
        HasDoorPreview = true;
        DoorPlacementHint = placement.Hint;

        foreach (var plan_space in PlanSpaces)
        {
            plan_space.IsDoorPlacementTarget =
                placement.IsValid && plan_space.Id == placement.RoomId;
        }
    }

    /// <summary>
    /// Coloca una puerta en el borde apuntado. Si la habitación ya tiene una
    /// pared sobre ese borde se le añade el hueco; si no, se crea la pared.
    /// Apuntar a una puerta existente la elimina. Cada cambio se puede deshacer
    /// con Ctrl+Z.
    /// </summary>
    public async Task PlaceDoorAtAsync(double pointer_x, double pointer_y)
    {
        if (ActivePlanTool != PlanToolKind.Door || _is_placing_door)
        {
            return;
        }

        var placement = CalculateDoorPlacement(pointer_x, pointer_y);
        ApplyDoorPlacement(placement);
        if (!placement.IsValid)
        {
            StatusMessage = placement.Hint;
            return;
        }

        if (placement.Removal is { } removal)
        {
            await RemoveDoorAsync(removal);
            return;
        }

        if (placement.Target is { } target)
        {
            await AddDoorAsync(target);
        }
    }

    private async Task AddDoorAsync(PlanDoorTarget target)
    {
        _is_placing_door = true;
        try
        {
            var before = ToWallInputs(target.Room.Walls);
            var walls = ToWallInputs(target.Room.Walls);
            var door = new SpaceDoorInput(
                target.DoorOffset,
                target.DoorWidth,
                target.DoorHeight);

            if (target.ExistingWallIndex >= 0 && target.ExistingWallIndex < walls.Count)
            {
                var existing = walls[target.ExistingWallIndex];
                var doors = (existing.Doors ?? []).Append(door).ToList();
                walls[target.ExistingWallIndex] = existing with { Doors = doors };
            }
            else
            {
                walls.Add(new SpaceWallInput(
                    target.WallStartX,
                    target.WallStartZ,
                    target.WallEndX,
                    target.WallEndZ,
                    target.WallThickness,
                    target.WallHeight,
                    [door]));
            }

            await SaveDoorChangeAsync(
                target.Room.SpaceId,
                before,
                walls,
                $"Puerta colocada en «{target.Room.Name}».",
                "Puerta colocada. Haz clic en otro borde para colocar otra; Ctrl+Z deshace.");
        }
        finally
        {
            _is_placing_door = false;
        }
    }

    /// <summary>
    /// Quita la puerta apuntada. Si la pared solo tenía esa puerta también se
    /// elimina, para volver al estado anterior a colocarla.
    /// </summary>
    private async Task RemoveDoorAsync(PlanDoorRemoval removal)
    {
        _is_placing_door = true;
        try
        {
            var before = ToWallInputs(removal.Room.Walls);
            var walls = ToWallInputs(removal.Room.Walls);
            if (removal.ExistingWallIndex < 0 || removal.ExistingWallIndex >= walls.Count)
            {
                return;
            }

            var wall = walls[removal.ExistingWallIndex];
            var doors = (wall.Doors ?? []).ToList();
            if (removal.DoorIndex < 0 || removal.DoorIndex >= doors.Count)
            {
                return;
            }

            doors.RemoveAt(removal.DoorIndex);
            if (doors.Count == 0)
            {
                walls.RemoveAt(removal.ExistingWallIndex);
            }
            else
            {
                walls[removal.ExistingWallIndex] = wall with { Doors = doors };
            }

            await SaveDoorChangeAsync(
                removal.Room.SpaceId,
                before,
                walls,
                $"Puerta quitada de «{removal.Room.Name}».",
                "Puerta eliminada. Ctrl+Z la restaura.");
        }
        finally
        {
            _is_placing_door = false;
        }
    }

    private async Task SaveDoorChangeAsync(
        Guid space_id,
        IReadOnlyList<SpaceWallInput> before,
        IReadOnlyList<SpaceWallInput> after,
        string status_message,
        string hint)
    {
        if (await SaveOpeningsChangeAsync(space_id, before, after, status_message))
        {
            DoorPlacementHint = hint;
        }
    }

    /// <summary>
    /// Guarda un conjunto de paredes y puertas, registra el cambio en el
    /// historial y recarga el nivel. Devuelve <c>false</c> si el guardado falla.
    /// </summary>
    private async Task<bool> SaveOpeningsChangeAsync(
        Guid space_id,
        IReadOnlyList<SpaceWallInput> before,
        IReadOnlyList<SpaceWallInput> after,
        string status_message)
    {
        var save_result = await _inventory_service.SaveSpaceOpeningsAsync(
            new SaveSpaceOpeningsCommand(space_id, after));
        if (save_result.IsFailure)
        {
            _dialog_service.ShowError(save_result.Error!.Message);
            StatusMessage = save_result.Error.Message;
            return false;
        }

        _plan_history.Record(new PlanOpeningsCommand(
            new PlanOpeningsSnapshot(space_id, before),
            new PlanOpeningsSnapshot(space_id, after),
            ApplyPlanOpeningsSnapshotAsync,
            status_message));
        RaisePlanHistoryChanged();

        await ReloadPlanLevelAfterDoorAsync();
        StatusMessage = status_message;
        return true;
    }

    /// <summary>
    /// Restaura un conjunto de paredes y puertas desde la pila de deshacer o
    /// rehacer, sin volver a registrar el cambio.
    /// </summary>
    private async Task<bool> ApplyPlanOpeningsSnapshotAsync(PlanOpeningsSnapshot snapshot)
    {
        try
        {
            var save_result = await _inventory_service.SaveSpaceOpeningsAsync(
                new SaveSpaceOpeningsCommand(snapshot.SpaceId, snapshot.Walls));
            if (save_result.IsFailure)
            {
                StatusMessage = save_result.Error!.Message;
                return false;
            }

            await ReloadPlanLevelAfterDoorAsync();
            ResetWallChain();
            return true;
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
            return false;
        }
    }

    private PlanDoorPlacement CalculateDoorPlacement(double pointer_x, double pointer_y) =>
        PlanDoorPlacementCalculator.Calculate(
            pointer_x,
            pointer_y,
            BuildDoorRooms(),
            PlanScale,
            _plan_origin_x,
            _plan_origin_y);

    private void ApplyDoorPlacement(PlanDoorPlacement placement)
    {
        DoorPreviewX1 = placement.Preview.X1;
        DoorPreviewY1 = placement.Preview.Y1;
        DoorPreviewX2 = placement.Preview.X2;
        DoorPreviewY2 = placement.Preview.Y2;
        IsDoorPreviewValid = placement.IsValid;
        IsDoorPreviewRemoval = placement.Removal is not null;
        HasDoorPreview = true;
        DoorPlacementHint = placement.Hint;

        foreach (var plan_space in PlanSpaces)
        {
            plan_space.IsDoorPlacementTarget =
                placement.IsValid && plan_space.Id == placement.RoomId;
        }
    }

    /// <summary>
    /// Actualiza la vista previa de la pared mientras el puntero se mueve.
    /// Antes del primer clic solo muestra el mensaje; después dibuja la línea
    /// y las medidas hasta el puntero.
    /// </summary>
    public void PreviewWallAt(double pointer_x, double pointer_y, bool use_magnetism = true)
    {
        if (ActivePlanTool != PlanToolKind.Wall)
        {
            return;
        }

        if (_wall_start is not { } start)
        {
            var point = ResolveWallStartPoint(pointer_x, pointer_y, use_magnetism);
            HasWallPreview = false;
            WallPlacementHint = point.IsSnapped
                ? "Inicio sobre una pared existente. Haz clic para fijarlo."
                : "Haz clic para fijar el inicio de la pared.";
            return;
        }

        var end = ResolveWallEndPoint(start, pointer_x, pointer_y, use_magnetism);
        ApplyWallDraft(PlanWallPlacementCalculator.CalculateDraft(
            start,
            end,
            PlanScale,
            _plan_origin_x,
            _plan_origin_y));
    }

    /// <summary>
    /// Primer clic: fija el inicio. Segundo clic: crea la pared recta entre los
    /// dos puntos y la guarda con deshacer. Ambos clics se unen a las paredes
    /// existentes cuando caen cerca de ellas.
    /// </summary>
    public async Task PlaceWallAtAsync(double pointer_x, double pointer_y, bool use_magnetism = true)
    {
        if (ActivePlanTool != PlanToolKind.Wall || _is_placing_wall)
        {
            return;
        }

        if (_wall_start is not { } start)
        {
            var point = ResolveWallStartPoint(pointer_x, pointer_y, use_magnetism);
            _wall_start = point;
            _wall_chain_points.Clear();
            _wall_chain_points.Add(point);
            _wall_chain_segments.Clear();
            HasWallStart = true;
            UpdateWallStartMarker();
            HasWallPreview = false;
            WallPlacementHint = point.IsSnapped
                ? "Inicio unido a una pared existente. Haz clic en el final; Esc cancela."
                : "Inicio fijado. Haz clic en el final de la pared (Alt: trazo libre); Esc cancela.";
            return;
        }

        var end = ResolveWallEndPoint(start, pointer_x, pointer_y, use_magnetism);
        var draft = PlanWallPlacementCalculator.CalculateDraft(
            start,
            end,
            PlanScale,
            _plan_origin_x,
            _plan_origin_y);
        ApplyWallDraft(draft);
        if (!draft.IsValid)
        {
            StatusMessage = draft.Hint;
            return;
        }

        await AddWallAsync(draft);
    }

    /// <summary>
    /// Descarta el inicio pendiente, la cadena de paredes y la vista previa.
    /// Se usa con Esc y al cambiar a otra herramienta.
    /// </summary>
    public void CancelWallDraft() => ResetWallChain();

    private void ResetWallChain()
    {
        _wall_start = null;
        _wall_chain_points.Clear();
        _wall_chain_segments.Clear();
        HasWallStart = false;
        ClearWallPlacementPreview();
    }

    /// <summary>Oculta la línea de vista previa y mantiene el inicio si existe.</summary>
    public void ClearWallPlacementPreview()
    {
        HasWallPreview = false;
        IsWallPreviewValid = false;
        WallPreviewX1 = 0;
        WallPreviewY1 = 0;
        WallPreviewX2 = 0;
        WallPreviewY2 = 0;
        WallPreviewLengthLabel = string.Empty;
        WallPreviewAngleLabel = string.Empty;
        WallPlacementHint = ActivePlanTool == PlanToolKind.Wall
            ? _wall_start is null
                ? "Haz clic para fijar el inicio de la pared."
                : "Inicio fijado. Haz clic en el final de la pared (Alt: trazo libre); Esc cancela."
            : string.Empty;
    }

    private PlanWallPoint ResolveWallPoint(double pointer_x, double pointer_y) =>
        PlanWallPlacementCalculator.ResolvePoint(
            pointer_x,
            pointer_y,
            GetViewedWalls(),
            PlanScale,
            _plan_origin_x,
            _plan_origin_y);

    private PlanWallPoint ResolveWallStartPoint(double pointer_x, double pointer_y, bool use_magnetism) =>
        PlanWallSnapCalculator.ResolveStart(
            pointer_x,
            pointer_y,
            GetViewedWalls(),
            PlanScale,
            _plan_origin_x,
            _plan_origin_y,
            PlanGridStepCentimeters,
            use_magnetism);

    /// <summary>
    /// Resuelve el final de la pared con los imanes de
    /// <see cref="PlanWallSnapCalculator"/>: extremos existentes, ángulos de
    /// 15°, longitud redondeada, cruces con otras paredes y alineación a
    /// escuadra. Con <c>Alt</c> el final sigue al puntero.
    /// </summary>
    private PlanWallPoint ResolveWallEndPoint(
        PlanWallPoint start,
        double pointer_x,
        double pointer_y,
        bool use_magnetism) =>
        PlanWallSnapCalculator.ResolveEnd(
            start,
            pointer_x,
            pointer_y,
            GetViewedWalls(),
            PlanScale,
            _plan_origin_x,
            _plan_origin_y,
            PlanGridStepCentimeters,
            use_magnetism);

    private static bool SamePoint(PlanWallPoint left, PlanWallPoint right) =>
        Math.Abs(left.X - right.X) < 0.05m
        && Math.Abs(left.Z - right.Z) < 0.05m;

    private void ApplyWallDraft(PlanWallDraft draft)
    {
        HasWallPreview = true;
        WallPreviewX1 = draft.Preview.X1;
        WallPreviewY1 = draft.Preview.Y1;
        WallPreviewX2 = draft.Preview.X2;
        WallPreviewY2 = draft.Preview.Y2;
        WallPreviewThickness = draft.Preview.Thickness;
        WallPreviewLabelX = draft.Preview.LabelX;
        WallPreviewLabelY = draft.Preview.LabelY;
        WallPreviewLengthLabel = draft.LengthLabel;
        WallPreviewAngleLabel = draft.AngleLabel;
        IsWallPreviewValid = draft.IsValid;
        WallPlacementHint = draft.Hint;
    }

    private void UpdateWallStartMarker()
    {
        if (_wall_start is not { } start)
        {
            HasWallStart = false;
            WallStartMarkerX = 0;
            WallStartMarkerY = 0;
            return;
        }

        var (pixel_x, pixel_y) = PlanWallPlacementCalculator.ToPixels(
            start.X,
            start.Z,
            PlanScale,
            _plan_origin_x,
            _plan_origin_y);
        WallStartMarkerX = pixel_x - 5;
        WallStartMarkerY = pixel_y - 5;
        HasWallStart = true;
    }

    private async Task AddWallAsync(PlanWallDraft draft)
    {
        if (_plan_view_space_id is not Guid space_id || GetViewedSpace() is not { } viewed)
        {
            return;
        }

        _is_placing_wall = true;
        try
        {
            var before = ToWallInputs(viewed.Walls);
            var walls = ToWallInputs(viewed.Walls);
            walls.Add(new SpaceWallInput(
                draft.Start.X,
                draft.Start.Z,
                draft.End.X,
                draft.End.Z,
                PlanWallPlacementCalculator.default_wall_thickness_centimeters,
                PlanWallPlacementCalculator.default_wall_height_centimeters));

            ClearWallPlacementPreview();

            if (!await SaveOpeningsChangeAsync(
                    space_id,
                    before,
                    walls,
                    $"Pared de {draft.LengthLabel} creada."))
            {
                return;
            }

            _wall_chain_segments.Add((draft.Start, draft.End));
            var closes_loop = draft.End.IsSnapped
                && _wall_chain_points.Count >= 3
                && SamePoint(draft.End, _wall_chain_points[0]);
            if (closes_loop)
            {
                await CreateRoomFromClosedWallsAsync();
                return;
            }

            if (draft.End.IsSnapped)
            {
                ResetWallChain();
                WallPlacementHint = "Pared creada y unida. Haz clic para empezar otra; Ctrl+Z deshace.";
                return;
            }

            // Sin unión: el dibujo continúa desde el final de la pared creada.
            _wall_start = draft.End;
            _wall_chain_points.Add(draft.End);
            UpdateWallStartMarker();
            HasWallPreview = false;
            WallPlacementHint = "Pared creada. El dibujo continúa desde el final; Esc cancela.";
        }
        finally
        {
            _is_placing_wall = false;
        }
    }

    /// <summary>
    /// Convierte un contorno de paredes cerrado en una habitación hija del
    /// espacio que se está viendo. Las paredes del contorno se trasladan a la
    /// nueva habitación con coordenadas relativas a su posición.
    /// </summary>
    private async Task CreateRoomFromClosedWallsAsync()
    {
        if (_is_creating_room_from_walls || _wall_chain_points.Count < 3)
        {
            ResetWallChain();
            return;
        }

        var points = _wall_chain_points.ToList();
        var segments = _wall_chain_segments.ToList();
        var min_x = points.Min(point => point.X);
        var min_z = points.Min(point => point.Z);
        var max_x = points.Max(point => point.X);
        var max_z = points.Max(point => point.Z);
        var width = max_x - min_x;
        var depth = max_z - min_z;
        if (width < SpaceOpeningRules.minimum_wall_length_centimeters
            || depth < SpaceOpeningRules.minimum_wall_length_centimeters
            || CalculatePolygonArea(points) < 1)
        {
            ResetWallChain();
            StatusMessage = "El contorno es demasiado pequeño para crear una habitación.";
            return;
        }

        var viewed = GetViewedSpace();
        var allowed_types = SpaceOptionsBuilder.GetAllowedChildTypes(viewed?.Type);
        if (allowed_types.Count == 0)
        {
            ResetWallChain();
            _dialog_service.ShowError("Este espacio no admite subespacios. Selecciona otro espacio.");
            return;
        }

        var room_type = allowed_types.Contains(SpaceType.Room)
            ? SpaceType.Room
            : allowed_types[0];
        var (_, room_height, _) = SpaceOptionsBuilder.SuggestDimensions(room_type);
        var sibling_count = viewed is null
            ? _space_tree_data.Count
            : _space_index.TryGetValue(viewed.Id, out var viewed_node)
                ? viewed_node.Children.Count
                : 0;
        var normalized_points = BuildNormalizedPolygon(points, min_x, min_z, width, depth);

        var editor_result = _dialog_service.ShowSpaceEditor(new SpaceEditorContext(
            allowed_types,
            room_type,
            viewed?.Id,
            viewed?.Name ?? "Raíz",
            sibling_count,
            SuggestedPositionX: min_x,
            SuggestedPositionZ: min_z,
            SuggestedShapeKind: SpaceShapeKind.Polygon,
            SuggestedWidth: width,
            SuggestedHeight: room_height,
            SuggestedDepth: depth,
            SuggestedShapePoints: normalized_points));
        if (editor_result is null)
        {
            ResetWallChain();
            return;
        }

        _is_creating_room_from_walls = true;
        try
        {
            var room_id = await CreateSpaceFromEditorAsync(editor_result, _plan_view_space_id);
            if (room_id is null)
            {
                ResetWallChain();
                return;
            }

            var scale_x = width > 0 ? editor_result.Width / width : 1;
            var scale_z = depth > 0 ? editor_result.Depth / depth : 1;
            var room_walls = segments
                .Select(segment => new SpaceWallInput(
                    (segment.Start.X - min_x) * scale_x,
                    (segment.Start.Z - min_z) * scale_z,
                    (segment.End.X - min_x) * scale_x,
                    (segment.End.Z - min_z) * scale_z,
                    PlanWallPlacementCalculator.default_wall_thickness_centimeters,
                    PlanWallPlacementCalculator.default_wall_height_centimeters))
                .ToList();

            if (GetViewedSpace() is { } current_view)
            {
                var remaining = ToWallInputs(current_view.Walls);
                foreach (var segment in segments)
                {
                    remaining.RemoveAll(wall => IsSameWall(wall, segment));
                }

                await _inventory_service.SaveSpaceOpeningsAsync(
                    new SaveSpaceOpeningsCommand(current_view.Id, remaining));
            }

            var child_result = await _inventory_service.SaveSpaceOpeningsAsync(
                new SaveSpaceOpeningsCommand(room_id.Value, room_walls));
            if (child_result.IsFailure)
            {
                StatusMessage = child_result.Error!.Message;
            }

            await ReloadPlanLevelAfterDoorAsync();
            StatusMessage = $"Habitación «{editor_result.Name}» creada con las paredes del contorno.";
        }
        catch (Exception exception)
        {
            HandleCommandError(exception);
        }
        finally
        {
            _is_creating_room_from_walls = false;
            ResetWallChain();
        }
    }

    private static bool IsSameWall(
        SpaceWallInput wall,
        (PlanWallPoint Start, PlanWallPoint End) segment) =>
        Math.Abs(wall.StartX - segment.Start.X) < 0.05m
        && Math.Abs(wall.StartZ - segment.Start.Z) < 0.05m
        && Math.Abs(wall.EndX - segment.End.X) < 0.05m
        && Math.Abs(wall.EndZ - segment.End.Z) < 0.05m;

    private static double CalculatePolygonArea(IReadOnlyList<PlanWallPoint> points)
    {
        var area = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            var next = points[(index + 1) % points.Count];
            area += ((double)points[index].X * (double)next.Z)
                - ((double)next.X * (double)points[index].Z);
        }

        return Math.Abs(area) / 2;
    }

    private static string BuildNormalizedPolygon(
        IReadOnlyList<PlanWallPoint> points,
        decimal min_x,
        decimal min_z,
        decimal width,
        decimal depth)
    {
        var coordinates = points.Select(point =>
        {
            var x = Math.Clamp((point.X - min_x) / width, 0, 1);
            var z = Math.Clamp((point.Z - min_z) / depth, 0, 1);
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{Math.Round(x, 4)},{Math.Round(z, 4)}");
        });
        return string.Join(';', coordinates);
    }

    private static List<SpaceWallInput> ToWallInputs(IReadOnlyList<SpaceWallDto> walls)
    {
        var inputs = new List<SpaceWallInput>(walls.Count);
        foreach (var wall in walls)
        {
            var doors = wall.Doors
                .Select(door => new SpaceDoorInput(
                    door.OffsetCentimeters,
                    door.Width,
                    door.Height,
                    door.IsOpening))
                .ToList();
            inputs.Add(new SpaceWallInput(
                wall.StartX,
                wall.StartZ,
                wall.EndX,
                wall.EndZ,
                wall.Thickness,
                wall.Height,
                doors));
        }

        return inputs;
    }

    private async Task ReloadPlanLevelAfterDoorAsync()
    {
        if (_plan_view_space_id is not Guid viewed_id)
        {
            return;
        }

        await SelectSpaceByIdInternalAsync(
            viewed_id,
            preserve_item: true,
            preserve_plan_history: true);
    }

    /// <summary>
    /// Ajusta el zoom para que todo el plano entre en la ventana sin recortes.
    /// Nunca supera el 100 %; devuelve el zoom aplicado.
    /// </summary>
    public double FitPlanToViewport(double viewport_width, double viewport_height)
    {
        var content_width = PlanZoom > 0 ? PlanCanvasWidth / PlanZoom : PlanCanvasWidth;
        var content_height = PlanZoom > 0 ? PlanCanvasHeight / PlanZoom : PlanCanvasHeight;
        PlanZoom = PlanViewportCalculator.CalculateFitZoom(
            content_width,
            content_height,
            viewport_width,
            viewport_height,
            PlanViewportCalculator.minimum_zoom,
            1.0);
        return PlanZoom;
    }

    private void ActivatePlanTool(string tool)
    {
        if (Enum.TryParse<PlanToolKind>(tool, ignoreCase: true, out var parsed_tool)
            && Enum.IsDefined(parsed_tool))
        {
            ActivePlanTool = parsed_tool;
        }
    }

    private void RaisePlanContainerChanged()
    {
        OnPropertyChanged(nameof(HasPlanContainer));
        OnPropertyChanged(nameof(PlanContainerWidth));
        OnPropertyChanged(nameof(PlanContainerHeight));
        OnPropertyChanged(nameof(PlanContainerGeometry));
        OnPropertyChanged(nameof(PlanContainerLabel));
        OnPropertyChanged(nameof(PlanContainerLabelLeft));
        OnPropertyChanged(nameof(PlanContainerLabelTop));
    }

    private void UpdatePlanCanvasSize()
    {
        var (canvas_width, canvas_height) = PlanLayoutCalculator.CalculateCanvasSize(
            BuildPlanRectangles(),
            _plan_origin_x,
            _plan_origin_y);
        PlanCanvasWidth = Math.Max(600, canvas_width);
        PlanCanvasHeight = Math.Max(360, canvas_height);
        UpdatePlanGrid();
    }

    private List<PlanPixelRect> BuildPlanRectangles()
    {
        var rectangles = PlanSpaces
            .Select(plan_space => new PlanPixelRect(
                plan_space.Left,
                plan_space.Top,
                plan_space.Width,
                plan_space.Height,
                plan_space.RotationAngle))
            .ToList();

        // Las paredes también definen el tamaño del lienzo: un espacio grande y
        // vacío no debe recortar su perímetro.
        foreach (var wall in PlanWalls)
        {
            rectangles.Add(new PlanPixelRect(
                Math.Min(wall.X1, wall.X2),
                Math.Min(wall.Y1, wall.Y2),
                Math.Abs(wall.X2 - wall.X1),
                Math.Abs(wall.Y2 - wall.Y1)));
        }

        return rectangles;
    }

    private void UpdatePlanGrid()
    {
        var grid = PlanGridBuilder.Build(PlanCanvasWidth, PlanCanvasHeight, PlanScale);
        PlanMinorGridLines.Clear();
        foreach (var line in grid.MinorLines)
        {
            PlanMinorGridLines.Add(line);
        }

        PlanMajorGridLines.Clear();
        foreach (var line in grid.MajorLines)
        {
            PlanMajorGridLines.Add(line);
        }

        _plan_grid_step_centimeters = grid.StepCentimeters;

        var (bar_centimeters, bar_width) = PlanLayoutCalculator.CalculateScaleBar(PlanScale);
        _plan_scale_bar_centimeters = bar_centimeters;
        _plan_scale_bar_width = bar_width;

        OnPropertyChanged(nameof(PlanGridLabel));
        OnPropertyChanged(nameof(PlanScaleBarLabel));
        OnPropertyChanged(nameof(PlanScaleBarWidth));
    }

    /// <summary>Hay un nivel arriba del espacio cuyo contenido muestra la tabla.</summary>
    public bool CanContentGoUp => _content_space_id is not null && _content_parent_id is not null;

    public string ContentGoUpToolTip =>
        _content_parent_id is Guid parent_id && _space_index.TryGetValue(parent_id, out var parent)
            ? $"Subir a «{parent.Name}»"
            : "Ya estás en el nivel más alto";

    /// <summary>
    /// Sube un nivel desde el contenido que muestra la tabla. Dentro del plano
    /// actual selecciona el contenedor (en 2D y 3D) sin mover la vista; si ya
    /// se está viendo el espacio completo, abre el espacio que lo contiene.
    /// </summary>
    private async Task ContentGoUpAsync()
    {
        if (_content_space_id is not Guid content_id || _content_parent_id is not Guid parent_id)
        {
            return;
        }

        if (content_id == SelectedSpace?.Id)
        {
            await SelectSpaceByIdInternalAsync(parent_id, preserve_item: false);
            return;
        }

        // El contenedor es el espacio que se está viendo: se quita la selección
        // y la tabla vuelve a mostrar su contenido completo.
        await SelectSharedSpaceAsync(parent_id == SelectedSpace?.Id ? null : parent_id);
    }

    private async Task GoUpAsync()
    {
        if (SelectedSpace?.ParentId is Guid parent_id)
        {
            await SelectSpaceByIdInternalAsync(parent_id, preserve_item: false);
        }
    }

    private async Task AddItemAsync(Guid? requested_default_space_id = null)
    {
        if (StorableSpaces.Count == 0)
        {
            _dialog_service.ShowError("Primero crea una habitación, mueble, estante o caja para guardar artículos.");
            return;
        }

        if (Categories.Count == 0)
        {
            _dialog_service.ShowError("No hay categorías disponibles.");
            return;
        }

        var default_space_id = requested_default_space_id is Guid requested_id
            && StorableSpaces.Any(space => space.Id == requested_id)
                ? requested_id
                : SelectedSpace is not null && SpaceOptionsBuilder.IsStorable(SelectedSpace.Type)
                    ? SelectedSpace.Id
            : StorableSpaces[0].Id;

        // «Guardar y agregar otro» vuelve a abrir el editor con la misma
        // categoría, unidad y espacio, sin pasar por el plano (T-12.11).
        var saved_space_ids = new List<Guid>();
        var last_saved_message = string.Empty;
        var keep_adding = true;
        while (keep_adding)
        {
            var known_items = await LoadKnownItemsAsync();
            var editor_result = _dialog_service.ShowItemEditor(new ItemEditorContext(
                Categories.ToList(),
                StorableSpaces.ToList(),
                default_space_id,
                IsEdit: false,
                ExistingItem: null,
                DefaultUnit: _last_item_unit ?? _preferences?.DefaultUnit ?? UnitOfMeasure.Unit,
                DefaultCategoryId: _last_item_category_id,
                KnownItems: known_items));

            if (editor_result is null)
            {
                break;
            }

            _last_item_category_id = editor_result.CategoryId;
            QuickAddCategory = Categories.FirstOrDefault(category => category.Id == editor_result.CategoryId) ?? QuickAddCategory;
            _last_item_unit = editor_result.Unit;
            default_space_id = editor_result.SpaceId;
            var saved = await SaveNewItemAsync(editor_result, known_items);
            if (saved)
            {
                saved_space_ids.Add(editor_result.SpaceId);
                last_saved_message = StatusMessage;
            }

            keep_adding = saved && editor_result.AddAnother;
        }

        if (saved_space_ids.Count == 0)
        {
            return;
        }

        await RefreshTreeAsync();
        if (SelectedSpace?.Id is Guid viewed_space_id)
        {
            // Se recarga el plano principal en el que ya está el usuario; crear
            // un artículo no debe abrir el interior del espacio destino.
            await SelectSpaceByIdInternalAsync(viewed_space_id, preserve_item: false);
        }

        if (PlanSpaces.FirstOrDefault(space => space.Id == saved_space_ids[^1]) is { } created_space)
        {
            SelectPlanSpace(created_space);
            await RefreshPlanSelectionContentsAsync();
        }

        // El plano recargado pisa la barra de estado: se repite lo guardado.
        StatusMessage = saved_space_ids.Count == 1
            ? last_saved_message
            : $"Se guardaron {saved_space_ids.Count} artículos.";
    }

    /// <summary>
    /// Guarda lo que devolvió el editor. Si ya hay un artículo con el mismo
    /// nombre, ofrece sumar la cantidad como un lote nuevo en vez de duplicarlo.
    /// No abre el artículo: un aviso breve confirma que se guardó (T-12.11).
    /// </summary>
    private async Task<bool> SaveNewItemAsync(
        ItemEditorResult editor_result,
        IReadOnlyList<ItemListRowDto> known_items)
    {
        var space_name = _space_index.TryGetValue(editor_result.SpaceId, out var space_node)
            ? space_node.Name
            : null;
        var existing = FindKnownItem(known_items, editor_result.Name);
        if (existing is not null
            && _dialog_service.Confirm(
                "Artículo existente",
                $"Ya hay «{existing.Name}» ({existing.LocationPath}). ¿Sumar {editor_result.Quantity.ToString("0.##", CultureInfo.CurrentCulture)} al existente en vez de crear otro?"))
        {
            var add_result = await _inventory_service.AddStockAsync(new AddStockCommand(
                existing.ItemId,
                editor_result.SpaceId,
                editor_result.Quantity,
                editor_result.ExpiryDate));
            if (add_result.IsFailure)
            {
                _dialog_service.ShowError(add_result.Error!.Message);
                StatusMessage = add_result.Error.Message;
                return false;
            }

            StatusMessage = $"Se sumó stock a «{existing.Name}».";
            _ = ShowToastAsync(space_name is null
                ? $"Sumado a «{existing.Name}»"
                : $"Sumado a «{existing.Name}» en {space_name}");
            return true;
        }

        var result = await _inventory_service.CreateItemAsync(new CreateItemCommand(
            editor_result.CategoryId,
            editor_result.Name,
            editor_result.Description,
            editor_result.Unit,
            editor_result.MinimumStock,
            editor_result.SpaceId,
            editor_result.Quantity,
            editor_result.ExpiryDate,
            editor_result.Barcode,
            editor_result.Brand,
            editor_result.ExtraData));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return false;
        }

        StatusMessage = $"Artículo «{editor_result.Name}» creado.";
        _ = ShowToastAsync(space_name is null
            ? $"«{editor_result.Name}» creado"
            : $"«{editor_result.Name}» creado en {space_name}");
        return true;
    }

    private async Task<IReadOnlyList<ItemListRowDto>> LoadKnownItemsAsync()
    {
        var result = await _inventory_service.ListItemsAsync();
        return result.IsSuccess ? result.Value! : [];
    }

    private static ItemListRowDto? FindKnownItem(IReadOnlyList<ItemListRowDto> known_items, string name)
    {
        var wanted = ItemNameSuggestions.Normalize(name);
        return wanted.Length == 0
            ? null
            : known_items.FirstOrDefault(item => ItemNameSuggestions.Normalize(item.Name) == wanted);
    }

    private async Task EditItemAsync()
    {
        if (SelectedItem is null)
        {
            return;
        }

        var current_item = SelectedItem.Detail.Item;
        var editor_result = _dialog_service.ShowItemEditor(new ItemEditorContext(
            Categories.ToList(),
            StorableSpaces.ToList(),
            SelectedItem.Detail.StockLots.FirstOrDefault()?.SpaceId,
            IsEdit: true,
            SelectedItem.Detail,
            DefaultUnit: _preferences?.DefaultUnit ?? UnitOfMeasure.Unit));

        if (editor_result is null)
        {
            return;
        }

        var result = await _inventory_service.UpdateItemAsync(new UpdateItemCommand(
            current_item.Id,
            editor_result.Name,
            editor_result.Description,
            editor_result.Unit,
            editor_result.MinimumStock,
            editor_result.Barcode,
            editor_result.Brand,
            current_item.ExpiryAlertDaysOverride,
            current_item.PurchasePrice,
            current_item.PurchaseDate,
            current_item.WarrantyUntil,
            current_item.SerialNumber,
            current_item.Tags,
            current_item.Notes,
            editor_result.ExtraData ?? current_item.ExtraData,
            CategoryId: editor_result.CategoryId));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        await LoadItemDetailAsync(current_item.Id, SelectedItem.LocationPath);
        StatusMessage = $"Artículo «{editor_result.Name}» actualizado.";
    }

    private async Task DeleteItemAsync()
    {
        if (SelectedItem is null)
        {
            return;
        }

        var item_id = SelectedItem.Detail.Item.Id;
        var item_name = SelectedItem.Name;
        var active_lot_count = SelectedItem.Lots.Count(lot => lot.Quantity > 0);
        var confirmation = active_lot_count == 0
            ? $"¿Eliminar «{item_name}»? Esta acción no se puede deshacer."
            : $"¿Eliminar «{item_name}»? Esta acción no se puede deshacer.\n\n" +
              $"También se eliminarán sus {active_lot_count} lote(s) con " +
              $"{SelectedItem.TotalLabel} en total; la salida queda en el historial.";
        if (!_dialog_service.Confirm("Eliminar artículo", confirmation))
        {
            return;
        }

        var result = active_lot_count == 0
            ? await _inventory_service.DeleteItemAsync(item_id)
            : await _inventory_service.DeleteItemWithLotsAsync(item_id);
        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        SelectedItem = null;
        SelectedItemLot = null;
        ItemPhoto = null;
        MoveTargetSpace = null;

        if (SelectedSpace is not null)
        {
            await SelectSpaceByIdInternalAsync(SelectedSpace.Id, preserve_item: false);
        }

        await RefreshTreeAsync();
        StatusMessage = $"Artículo «{item_name}» eliminado.";
    }

    /// <summary>
    /// Adjunta una foto desde una ruta concreta. La usa el arrastre de archivos
    /// sobre el panel de detalle, sin abrir el selector de archivos.
    /// </summary>
    public async Task AttachPhotoFromPathAsync(string file_path)
    {
        if (SelectedItem is null || string.IsNullOrWhiteSpace(file_path))
        {
            return;
        }

        await AttachPhotoCoreAsync(file_path);
    }

    private async Task AttachPhotoAsync()
    {
        if (SelectedItem is null)
        {
            return;
        }

        var file_path = _dialog_service.PickImageFile();
        if (string.IsNullOrWhiteSpace(file_path))
        {
            return;
        }

        await AttachPhotoCoreAsync(file_path);
    }

    private async Task AttachPhotoCoreAsync(string file_path)
    {
        if (SelectedItem is null)
        {
            return;
        }

        var result = await _inventory_service.AttachItemPhotoAsync(SelectedItem.Detail.Item.Id, file_path);
        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        await LoadItemPhotoAsync(SelectedItem.Detail.Item.Id);
        StatusMessage = "Foto agregada al artículo.";
    }

    private async Task AddStockAsync()
    {
        if (SelectedItem is null || !TryReadPositiveQuantity(out var quantity))
        {
            return;
        }

        var target_space_id = SelectedItemLot?.SpaceId ?? SelectedSpace?.Id;
        if (target_space_id is null)
        {
            _dialog_service.ShowError("Selecciona un lote o un espacio para agregar stock.");
            return;
        }

        var expiry_date = NewLotExpiryDate is DateTime date
            ? DateOnly.FromDateTime(date)
            : (DateOnly?)null;

        var result = await _inventory_service.AddStockAsync(new AddStockCommand(
            SelectedItem.Detail.Item.Id,
            target_space_id.Value,
            quantity,
            expiry_date,
            "Entrada desde escritorio"));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        await ReloadItemAndSpaceAsync();
        StatusMessage = $"Entrada de {DisplayText.ForQuantity(quantity)} registrada.";
    }

    private async Task RemoveStockAsync()
    {
        if (SelectedItem is null || SelectedItemLot is null || !TryReadPositiveQuantity(out var quantity))
        {
            return;
        }

        var result = await _inventory_service.RemoveStockAsync(new RemoveStockCommand(
            SelectedItemLot.Id,
            quantity,
            "Salida desde escritorio"));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        await ReloadItemAndSpaceAsync();
        StatusMessage = $"Salida de {DisplayText.ForQuantity(quantity)} registrada.";
    }

    private async Task RemoveOneFromLotAsync(ILotRowViewModel lot)
    {
        var removed_quantity = Math.Min(1m, lot.Quantity);
        var result = await _inventory_service.RemoveStockAsync(new RemoveStockCommand(
            lot.LotId,
            removed_quantity,
            "Salida desde escritorio"));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        await RefreshAfterLotChangeAsync();
        StatusMessage = $"Se quitó {DisplayText.ForQuantity(removed_quantity)} de {lot.Description}.";
    }

    private async Task DeleteLotAsync(ILotRowViewModel lot)
    {
        if (!_dialog_service.Confirm(
                "Eliminar lote",
                $"¿Eliminar {lot.Description} con {DisplayText.ForQuantity(lot.Quantity)} unidad(es)?\n\n" +
                "El lote desaparece y la salida queda registrada en el historial."))
        {
            return;
        }

        var result = await _inventory_service.DeleteLotAsync(new DeleteLotCommand(
            lot.LotId,
            "Lote eliminado desde escritorio"));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        await RefreshAfterLotChangeAsync();
        StatusMessage = $"Se eliminó {lot.Description}.";
    }

    /// <summary>
    /// Recarga lo que muestra el lote modificado: el artículo abierto o, si se
    /// actuó desde la lista de un espacio, ese espacio y el que se está viendo.
    /// </summary>
    private async Task RefreshAfterLotChangeAsync()
    {
        if (SelectedItem is not null)
        {
            await ReloadItemAndSpaceAsync();
            return;
        }

        var detail_space_id = SelectedDetailSpace?.Id;
        if (SelectedSpace is not null)
        {
            await SelectSpaceByIdInternalAsync(SelectedSpace.Id, preserve_item: false);
        }

        if (detail_space_id is Guid space_id && space_id != SelectedSpace?.Id)
        {
            var result = await _inventory_service.GetSpaceContentsAsync(space_id);
            if (result.IsSuccess)
            {
                var contents = result.Value!;
                SetSelectedDetailSpace(contents.Space, contents.ChildSpaces.Count, contents.StockLots);
            }
        }
    }

    private async Task AdjustStockAsync()
    {
        if (SelectedItem is null || SelectedItemLot is null || !TryReadNonNegativeQuantity(out var new_quantity))
        {
            return;
        }

        var result = await _inventory_service.AdjustStockAsync(new AdjustStockCommand(
            SelectedItemLot.Id,
            new_quantity,
            "Ajuste desde escritorio"));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        await ReloadItemAndSpaceAsync();
        StatusMessage = $"Stock ajustado a {DisplayText.ForQuantity(new_quantity)}.";
    }

    private async Task MoveItemAsync()
    {
        if (SelectedItem is null || MoveTargetSpace is null)
        {
            return;
        }

        var destination = MoveTargetSpace;
        var active_lots = SelectedItem.Detail.StockLots
            .Where(lot => lot.Status == "Active")
            .ToList();
        if (active_lots.Count == 0 || active_lots.All(lot => lot.SpaceId == destination.Id))
        {
            _dialog_service.ShowError("El artículo ya está en ese espacio.");
            return;
        }

        if (!_dialog_service.Confirm(
                "Mover artículo",
                $"¿Mover todos los lotes de «{SelectedItem.Name}» a «{destination.DisplayName}»?"))
        {
            return;
        }

        var result = await _inventory_service.MoveItemAsync(new MoveItemCommand(
            SelectedItem.Detail.Item.Id,
            destination.Id));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        // Se queda en el nivel que se estaba viendo: saltar al destino abría la
        // vista interior del mueble y sacaba al usuario de donde estaba trabajando.
        await ReloadItemAndSpaceAsync();
        StatusMessage = $"Artículo movido a «{destination.DisplayName}».";
    }

    /// <summary>
    /// Mueve todos los lotes activos de un artículo al espacio del plano donde
    /// se ha soltado, sin cambiar el nivel que se está viendo.
    /// </summary>
    public Task<bool> MoveItemToPlanSpaceAsync(PlanSpaceViewModel target_space, Guid item_id)
    {
        ArgumentNullException.ThrowIfNull(target_space);
        return MoveItemToSpaceAsync(
            target_space.Id,
            target_space.Name,
            target_space.AcceptsItems,
            item_id);
    }

    /// <summary>Mueve un artículo al espacio que muestra la tabla inferior.</summary>
    public async Task<bool> MoveItemToContentSpaceAsync(Guid item_id)
    {
        if (_content_space_id is not Guid space_id || string.IsNullOrWhiteSpace(_content_space_name))
        {
            StatusMessage = "No hay un espacio de destino en la tabla.";
            return false;
        }

        var accepts_items = PlanSpaces
            .FirstOrDefault(candidate => candidate.Id == space_id)?.AcceptsItems
            ?? (space_id == SelectedSpace?.Id
                && SelectedSpace is { } space
                && SpaceOptionsBuilder.IsStorable(space.Type));
        return await MoveItemToSpaceAsync(
            space_id,
            _content_space_name,
            accepts_items,
            item_id);
    }

    private async Task<bool> MoveItemToSpaceAsync(
        Guid target_space_id,
        string target_space_name,
        bool accepts_items,
        Guid item_id)
    {
        if (!accepts_items)
        {
            StatusMessage = $"«{target_space_name}» no puede almacenar artículos.";
            return false;
        }

        var detail_result = await _inventory_service.GetItemDetailAsync(item_id);
        if (detail_result.IsFailure)
        {
            StatusMessage = detail_result.Error!.Message;
            return false;
        }

        var detail = detail_result.Value!;
        var active_lots = detail.StockLots
            .Where(lot => lot.Status == "Active" && lot.Quantity > 0)
            .ToList();
        if (active_lots.Count == 0)
        {
            StatusMessage = $"«{detail.Item.Name}» no tiene lotes activos para mover.";
            return false;
        }

        if (active_lots.All(lot => lot.SpaceId == target_space_id))
        {
            StatusMessage = $"«{detail.Item.Name}» ya está en «{target_space_name}».";
            return false;
        }

        if (!_dialog_service.Confirm(
                "Mover artículo",
                $"¿Mover todos los lotes de «{detail.Item.Name}» a «{target_space_name}»?"))
        {
            StatusMessage = "Movimiento cancelado.";
            return false;
        }

        var result = await _inventory_service.MoveItemAsync(new MoveItemCommand(
            item_id,
            target_space_id));
        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return false;
        }

        IsSearchOpen = false;
        await ReloadAfterPlanDropAsync(item_id);
        StatusMessage = $"«{detail.Item.Name}» movido a «{target_space_name}».";
        return true;
    }

    private async Task ReloadAfterPlanDropAsync(Guid moved_item_id)
    {
        if (SelectedSpace?.Id is Guid current_space_id)
        {
            await SelectSpaceByIdInternalAsync(current_space_id, preserve_item: true);
        }

        if (SelectedItem?.Detail.Item.Id == moved_item_id)
        {
            await LoadItemDetailAsync(moved_item_id, string.Empty);
        }
    }

    private Task AddSpaceAsync() =>
        AddSpaceAsync(
            SelectedSpace is { } space
                ? new SpaceParent(space.Id, space.Name, space.Type)
                : null,
            SelectedSpace?.Id);

    private Task AddDetailSpaceAsync() =>
        SelectedDetailSpace is { } space
            ? AddSpaceAsync(
                new SpaceParent(space.Id, space.Name, space.Type),
                SelectedSpace?.Id)
            : Task.CompletedTask;

    private Task AddDetailItemAsync() => AddItemAsync(SelectedDetailSpace?.Id);

    private async Task AddSpaceAsync(
        SpaceParent? parent_space,
        Guid? viewed_space_id,
        CancellationToken cancellation_token = default)
    {
        var allowed_types = SpaceOptionsBuilder.GetAllowedChildTypes(parent_space?.Type);
        if (allowed_types.Count == 0)
        {
            _dialog_service.ShowError("Este espacio no admite subespacios. Selecciona otro espacio.");
            return;
        }

        var sibling_count = parent_space is null
            ? _space_tree_data.Count
            : _space_index.TryGetValue(parent_space.Id, out var parent_node)
                ? parent_node.Children.Count
                : 0;

        var editor_result = _dialog_service.ShowSpaceEditor(new SpaceEditorContext(
            allowed_types,
            allowed_types[0],
            parent_space?.Id,
            parent_space?.Name ?? "Raíz",
            sibling_count));

        if (editor_result is null)
        {
            return;
        }

        await CreateSpaceFromEditorAsync(editor_result, viewed_space_id, cancellation_token);
    }

    private async Task<Guid?> CreateSpaceFromEditorAsync(
        SpaceEditorResult editor_result,
        Guid? viewed_space_id,
        CancellationToken cancellation_token = default)
    {
        var result = await _inventory_service.CreateSpaceAsync(new CreateSpaceCommand(
            editor_result.Type,
            editor_result.Name,
            editor_result.ParentId,
            editor_result.Description,
            editor_result.PositionX,
            0,
            editor_result.PositionZ,
            editor_result.Width,
            editor_result.Height,
            editor_result.Depth,
            0,
            editor_result.Color,
            ShapeKind: editor_result.ShapeKind,
            ShapePoints: editor_result.ShapePoints));

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return null;
        }

        await RefreshTreeAsync(cancellation_token);

        // Se vuelve a cargar el nivel que se estaba viendo, no el espacio
        // creado. Así crear una habitación no cambia el plano ni el enfoque.
        if (viewed_space_id is Guid current_space_id)
        {
            await SelectSpaceByIdInternalAsync(
                current_space_id,
                preserve_item: true,
                cancellation_token);

            var created_space = PlanSpaces.FirstOrDefault(candidate => candidate.Id == result.Value);
            if (created_space is not null)
            {
                SelectPlanSpace(created_space);
                await RefreshPlanSelectionContentsAsync(cancellation_token);
            }
        }

        StatusMessage = $"Espacio «{editor_result.Name}» creado.";
        return result.Value;
    }

    private sealed record SpaceParent(Guid Id, string Name, SpaceType Type);

    private Task EditSpaceAsync() =>
        SelectedSpace is { } space
            ? EditSpaceAsync(space, space.Id)
            : Task.CompletedTask;

    private Task EditDetailSpaceAsync() =>
        SelectedDetailSpace is { } space
            ? EditSpaceAsync(space, SelectedSpace?.Id ?? space.Id)
            : Task.CompletedTask;

    private async Task EditSpaceAsync(SpaceDto current_space, Guid viewed_space_id)
    {
        var parent_name = current_space.ParentId is Guid parent_id
            && _space_index.TryGetValue(parent_id, out var parent_node)
                ? parent_node.Name
                : "Raíz";
        var sibling_count = _space_index.TryGetValue(current_space.Id, out var current_node)
            ? current_node.Children.Count
            : 0;
        var move_targets = SpaceOptionsBuilder.BuildParentOptions(
            _space_tree_data,
            current_space.Id,
            current_space.Type);

        var editor_result = _dialog_service.ShowSpaceEditor(new SpaceEditorContext(
            [current_space.Type],
            current_space.Type,
            current_space.ParentId,
            parent_name,
            sibling_count,
            IsEdit: true,
            ExistingSpace: current_space,
            MoveTargets: move_targets));

        if (editor_result is null)
        {
            return;
        }

        var parent_changed = editor_result.ParentId != current_space.ParentId;
        var should_move = parent_changed || editor_result.PlaceAutomatically;
        var update_result = await _inventory_service.UpdateSpaceAsync(new UpdateSpaceCommand(
            current_space.Id,
            editor_result.Name,
            editor_result.Description,
            should_move ? null : editor_result.PositionX,
            null,
            should_move ? null : editor_result.PositionZ,
            editor_result.Width,
            editor_result.Height,
            editor_result.Depth,
            null,
            editor_result.Color,
            ShapeKind: editor_result.ShapeKind,
            ShapePoints: editor_result.ShapePoints));

        if (update_result.IsFailure)
        {
            _dialog_service.ShowError(update_result.Error!.Message);
            StatusMessage = update_result.Error.Message;
            return;
        }

        var moved = false;
        if (should_move)
        {
            var move_result = await _inventory_service.MoveSpaceAsync(
                new MoveSpaceCommand(
                    current_space.Id,
                    editor_result.ParentId,
                    PositionX: editor_result.PlaceAutomatically ? null : editor_result.PositionX,
                    PositionZ: editor_result.PlaceAutomatically ? null : editor_result.PositionZ,
                    PlaceAutomatically: editor_result.PlaceAutomatically));

            if (move_result.IsFailure)
            {
                _dialog_service.ShowError(move_result.Error!.Message);
                StatusMessage = move_result.Error.Message;
                await RefreshTreeAsync();
                await RefreshAfterSpaceEditAsync(viewed_space_id, current_space.Id);
                return;
            }

            moved = true;
        }

        await RefreshTreeAsync();
        await RefreshAfterSpaceEditAsync(viewed_space_id, current_space.Id);
        StatusMessage = moved
            ? $"Espacio «{editor_result.Name}» actualizado y movido."
            : $"Espacio «{editor_result.Name}» actualizado.";
    }

    private async Task RefreshAfterSpaceEditAsync(Guid viewed_space_id, Guid edited_space_id)
    {
        var target_view_id = _space_index.ContainsKey(viewed_space_id)
            ? viewed_space_id
            : edited_space_id;
        await SelectSpaceByIdInternalAsync(target_view_id, preserve_item: false);

        if (edited_space_id == target_view_id)
        {
            return;
        }

        if (PlanSpaces.FirstOrDefault(space => space.Id == edited_space_id) is { } plan_space)
        {
            SelectPlanSpace(plan_space);
            await RefreshPlanSelectionContentsAsync();
        }
        else
        {
            await RefreshContentRowsAsync(edited_space_id);
        }
    }

    private Task DeleteSpaceAsync() =>
        SelectedSpace is { } space
            ? DeleteSpaceAsync(space)
            : Task.CompletedTask;

    private Task DeleteDetailSpaceAsync() =>
        SelectedDetailSpace is { ParentId: not null } space
            ? DeleteSpaceAsync(space)
            : Task.CompletedTask;

    private async Task DeleteSpaceAsync(SpaceDto selected_space)
    {
        var space_id = selected_space.Id;
        var space_name = selected_space.Name;
        var parent_id = selected_space.ParentId;

        if (!_dialog_service.Confirm(
                "Eliminar espacio",
                $"¿Eliminar «{space_name}»? Esta acción no se puede deshacer."))
        {
            return;
        }

        var result = await _inventory_service.DeleteSpaceAsync(space_id, cascade: false);
        if (result.IsFailure && result.Error?.Code == "Space.HasContent")
        {
            var cascade = _dialog_service.Confirm(
                "Eliminar con contenido",
                $"«{space_name}» tiene subespacios o artículos. ¿Eliminar también todo su contenido?");

            if (!cascade)
            {
                return;
            }

            result = await _inventory_service.DeleteSpaceAsync(space_id, cascade: true);
        }

        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return;
        }

        // El borrado no entra al historial: los pasos guardados podrían apuntar
        // al espacio eliminado o a su contenido y quedarían sin poder aplicarse.
        _plan_history.Clear();
        RaisePlanHistoryChanged();
        await RefreshTreeAsync();

        // El plano principal no cambia al eliminar: se recarga la casa y, si
        // sigue existiendo, se marca el espacio padre dentro de ese plano.
        var main_space_id = SpaceTree.FirstOrDefault()?.Id;
        if (main_space_id is Guid main_id)
        {
            await SelectSpaceByIdInternalAsync(main_id, preserve_item: false);
            if (parent_id is Guid parent
                && PlanSpaces.FirstOrDefault(space => space.Id == parent) is { } parent_space)
            {
                SelectPlanSpace(parent_space);
                await RefreshPlanSelectionContentsAsync();
            }
        }
        else
        {
            SelectedSpace = null;
            SetSelectedDetailSpace(null, 0, []);
            SelectedItem = null;
            PlanSpaces.Clear();
            Breadcrumbs.Clear();
            SpaceLots.Clear();
        }

        StatusMessage = $"Espacio «{space_name}» eliminado.";
    }

    private async Task OpenSpaceLotItemAsync()
    {
        if (SelectedSpaceLot is null || SelectedDetailSpace is null)
        {
            return;
        }

        await LoadItemDetailAsync(
            SelectedSpaceLot.ItemId,
            BuildLocationPathForSpaceId(SelectedDetailSpace.Id));
    }

    private async Task LoadItemDetailAsync(Guid item_id, string location_path)
    {
        var result = await _inventory_service.GetItemDetailAsync(item_id);
        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return;
        }

        var detail = result.Value!;
        var resolved_path = string.IsNullOrWhiteSpace(location_path)
            ? BuildLocationPathForDetail(detail)
            : location_path;

        ClearSpatialSelectionForItem();
        SelectedItem = new ItemDetailViewModel(detail, resolved_path, Today);
        SelectedItemLot = SelectedItem.Lots.FirstOrDefault();

        var first_space_id = ResolvePrimarySpaceId(detail);
        MoveTargetSpace = first_space_id is Guid space_id
            ? StorableSpaces.FirstOrDefault(option => option.Id == space_id)
            : null;

        await LoadItemPhotoAsync(item_id);
        OnPropertyChanged(nameof(HasSelectedSpace));
        OnPropertyChanged(nameof(IsDetailEmpty));
    }

    private async Task ReloadItemAndSpaceAsync(Guid? target_space_id = null)
    {
        if (SelectedItem is null)
        {
            return;
        }

        var item_id = SelectedItem.Detail.Item.Id;
        var space_id = target_space_id ?? SelectedSpace?.Id;

        await LoadItemDetailAsync(item_id, string.Empty);
        if (space_id is Guid current_space_id)
        {
            await SelectSpaceByIdInternalAsync(current_space_id, preserve_item: true);
        }
    }

    private async Task LoadItemPhotoAsync(Guid item_id)
    {
        ItemPhoto = null;
        var result = await _inventory_service.GetPrimaryItemPhotoAsync(item_id);
        if (result.IsFailure)
        {
            return;
        }

        ItemPhoto = CreateImage(result.Value!.Bytes);
    }

    private string BuildLocationPathForDetail(ItemDetailDto detail)
    {
        var active_lots = detail.StockLots
            .Where(lot => lot.Status == "Active")
            .ToList();
        var lots = active_lots.Count > 0 ? active_lots : detail.StockLots;

        var paths = lots
            .Select(lot => BuildLocationPathForSpaceId(lot.SpaceId))
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct()
            .ToList();

        return string.Join("; ", paths);
    }

    private static Guid? ResolvePrimarySpaceId(ItemDetailDto detail) =>
        detail.StockLots.FirstOrDefault(lot => lot.Status == "Active")?.SpaceId
        ?? detail.StockLots.FirstOrDefault()?.SpaceId;

    private string BuildLocationPathForSpaceId(Guid space_id)
    {
        var parts = new List<string>();
        var visited_ids = new HashSet<Guid>();
        SpaceTreeItemDto? current = _space_index.TryGetValue(space_id, out var node) ? node : null;

        while (current is not null && visited_ids.Add(current.Id))
        {
            parts.Add(current.Name);
            current = current.ParentId.HasValue && _space_index.TryGetValue(current.ParentId.Value, out var parent)
                ? parent
                : null;
        }

        parts.Reverse();
        return string.Join(" › ", parts);
    }

    private void ScheduleSearch()
    {
        _search_cancellation?.Cancel();
        _search_cancellation?.Dispose();
        _search_cancellation = new CancellationTokenSource();
        var cancellation_token = _search_cancellation.Token;
        _pending_search_task = SearchAfterDelayAsync(cancellation_token);
    }

    private async Task SearchAfterDelayAsync(CancellationToken cancellation_token)
    {
        try
        {
            await Task.Delay(_search_debounce, cancellation_token);
            await SearchAsync(cancellation_token);
        }
        catch (OperationCanceledException)
        {
            // La búsqueda anterior fue reemplazada por una más reciente.
        }
    }

    private bool TryReadPositiveQuantity(out decimal quantity)
    {
        if (!TryReadQuantity(out quantity))
        {
            return false;
        }

        if (quantity <= 0)
        {
            _dialog_service.ShowError("La cantidad debe ser mayor que cero.");
            return false;
        }

        return true;
    }

    private bool TryReadNonNegativeQuantity(out decimal quantity)
    {
        if (!TryReadQuantity(out quantity))
        {
            return false;
        }

        if (quantity < 0)
        {
            _dialog_service.ShowError("La cantidad no puede ser negativa.");
            return false;
        }

        return true;
    }

    private bool TryReadQuantity(out decimal quantity)
    {
        if (decimal.TryParse(StockQuantityText, NumberStyles.Number, CultureInfo.CurrentCulture, out quantity)
            || decimal.TryParse(StockQuantityText, NumberStyles.Number, CultureInfo.InvariantCulture, out quantity))
        {
            return true;
        }

        _dialog_service.ShowError("La cantidad debe ser un número válido.");
        return false;
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

    private void RaiseSpaceDetailProperties()
    {
        OnPropertyChanged(nameof(HasSelectedSpace));
        OnPropertyChanged(nameof(IsDetailEmpty));
        OnPropertyChanged(nameof(ShowSelectedSpaceDetails));
        OnPropertyChanged(nameof(SelectedSpaceTitle));
        OnPropertyChanged(nameof(SelectedSpaceTypeLabel));
        OnPropertyChanged(nameof(SelectedSpaceDescription));
        OnPropertyChanged(nameof(SelectedSpaceDimensions));
        OnPropertyChanged(nameof(SelectedSpaceChildCount));
        OnPropertyChanged(nameof(SelectedSpaceLotCount));
        OnPropertyChanged(nameof(HasSelectedPlanWall));
    }

    private void RaisePlanWallSelectionProperties()
    {
        OnPropertyChanged(nameof(SelectedPlanWall));
        OnPropertyChanged(nameof(HasSelectedPlanWall));
        OnPropertyChanged(nameof(SelectedPlanWallTitle));
        OnPropertyChanged(nameof(SelectedPlanWallSummary));
        OnPropertyChanged(nameof(SelectedPlanWallOpenings));
        OnPropertyChanged(nameof(HasSelectedSpace));
        OnPropertyChanged(nameof(ShowSelectedSpaceDetails));
        OnPropertyChanged(nameof(IsDetailEmpty));
        RefreshCommandStates();
    }

    private static ImageSource CreateImage(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}

public sealed record UnitOption(UnitOfMeasure Value, string Label);
