using System.Collections.ObjectModel;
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

namespace HomeInventory.Desktop.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private const double base_plan_scale = 0.4;

    private readonly IInventoryService _inventory_service;
    private readonly IDialogService _dialog_service;
    private readonly IThemeService _theme_service;
    private readonly IClock _clock;
    private readonly TimeSpan _search_debounce;
    private readonly List<RelayCommandBase> _commands = [];
    private readonly Dictionary<Guid, SpaceTreeItemDto> _space_index = new();
    private readonly PlanLayoutHistory _plan_history = new();
    private Guid? _search_highlight_space_id;

    private IReadOnlyList<SpaceTreeItemDto> _space_tree_data = [];
    private SpaceDto? _selected_space;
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
    private string _server_status = "Servidor local: detenido.";
    private string _space_filter_text = string.Empty;
    private double _plan_zoom = 1.0;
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

        RefreshCommand = Register(new AsyncRelayCommand(RefreshAsync, on_error: HandleCommandError));
        SearchCommand = Register(new AsyncRelayCommand(() => SearchAsync(), on_error: HandleCommandError));
        ClearSearchCommand = Register(new RelayCommand(ClearSearch));
        GoUpCommand = Register(new AsyncRelayCommand(GoUpAsync, () => SelectedSpace?.ParentId is not null, HandleCommandError));
        AddItemCommand = Register(new AsyncRelayCommand(AddItemAsync, () => StorableSpaces.Count > 0, HandleCommandError));
        EditItemCommand = Register(new AsyncRelayCommand(EditItemAsync, () => HasSelectedItem, HandleCommandError));
        DeleteItemCommand = Register(new AsyncRelayCommand(DeleteItemAsync, () => HasSelectedItem, HandleCommandError));
        AttachPhotoCommand = Register(new AsyncRelayCommand(AttachPhotoAsync, () => HasSelectedItem, HandleCommandError));
        AddStockCommand = Register(new AsyncRelayCommand(AddStockAsync, () => HasSelectedItem, HandleCommandError));
        RemoveStockCommand = Register(new AsyncRelayCommand(RemoveStockAsync, () => SelectedItemLot is not null, HandleCommandError));
        AdjustStockCommand = Register(new AsyncRelayCommand(AdjustStockAsync, () => SelectedItemLot is not null, HandleCommandError));
        MoveItemCommand = Register(new AsyncRelayCommand(
            MoveItemAsync,
            () => HasSelectedItem && MoveTargetSpace is not null
                && SelectedItem!.Detail.StockLots.Any(lot =>
                    lot.Status == "Active" && lot.SpaceId != MoveTargetSpace.Id),
            HandleCommandError));
        AddSpaceCommand = Register(new AsyncRelayCommand(AddSpaceAsync, on_error: HandleCommandError));
        EditSpaceCommand = Register(new AsyncRelayCommand(
            EditSpaceAsync,
            () => SelectedSpace is not null,
            HandleCommandError));
        DeleteSpaceCommand = Register(new AsyncRelayCommand(
            DeleteSpaceAsync,
            () => SelectedSpace is { ParentId: not null },
            HandleCommandError));
        OpenSpaceLotItemCommand = Register(new AsyncRelayCommand(
            OpenSpaceLotItemAsync,
            () => SelectedSpaceLot is not null,
            HandleCommandError));
        NavigateBreadcrumbCommand = Register(new AsyncRelayCommand<BreadcrumbItem>(
            breadcrumb => SelectSpaceByIdInternalAsync(breadcrumb.Id, preserve_item: false),
            on_error: HandleCommandError));
        OpenPlanSpaceCommand = Register(new AsyncRelayCommand<PlanSpaceViewModel>(
            plan_space => SelectSpaceByIdInternalAsync(plan_space.Id, preserve_item: false),
            on_error: HandleCommandError));
        ToggleThemeCommand = Register(new AsyncRelayCommand(ToggleThemeAsync, on_error: HandleCommandError));
        OpenPreferencesCommand = Register(new AsyncRelayCommand(OpenPreferencesAsync, on_error: HandleCommandError));
        ChangePasswordCommand = Register(new RelayCommand(ChangePassword));
        ZoomInCommand = Register(new RelayCommand(() => PlanZoom += 0.15));
        ZoomOutCommand = Register(new RelayCommand(() => PlanZoom -= 0.15));
        ResetZoomCommand = Register(new RelayCommand(() => PlanZoom = 1.0));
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

    public ObservableCollection<SearchResultDto> SearchResults { get; } = [];

    public ObservableCollection<SpaceLotRowViewModel> SpaceLots { get; } = [];

    public ObservableCollection<CategoryDto> Categories { get; } = [];

    public ObservableCollection<SpaceOption> StorableSpaces { get; } = [];

    public IReadOnlyList<StatusFilterOption> StatusFilters { get; }

    public IReadOnlyList<UnitOption> Units { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand SearchCommand { get; }

    public RelayCommand ClearSearchCommand { get; }

    public AsyncRelayCommand GoUpCommand { get; }

    public AsyncRelayCommand AddItemCommand { get; }

    public AsyncRelayCommand EditItemCommand { get; }

    public AsyncRelayCommand DeleteItemCommand { get; }

    public AsyncRelayCommand AttachPhotoCommand { get; }

    public AsyncRelayCommand AddStockCommand { get; }

    public AsyncRelayCommand RemoveStockCommand { get; }

    public AsyncRelayCommand AdjustStockCommand { get; }

    public AsyncRelayCommand MoveItemCommand { get; }

    public AsyncRelayCommand AddSpaceCommand { get; }

    public AsyncRelayCommand EditSpaceCommand { get; }

    public AsyncRelayCommand DeleteSpaceCommand { get; }

    public AsyncRelayCommand OpenSpaceLotItemCommand { get; }

    public AsyncRelayCommand<BreadcrumbItem> NavigateBreadcrumbCommand { get; }

    public AsyncRelayCommand<PlanSpaceViewModel> OpenPlanSpaceCommand { get; }

    public AsyncRelayCommand ToggleThemeCommand { get; }

    public AsyncRelayCommand OpenPreferencesCommand { get; }

    public RelayCommand ChangePasswordCommand { get; }

    public RelayCommand ZoomInCommand { get; }

    public RelayCommand ZoomOutCommand { get; }

    public RelayCommand ResetZoomCommand { get; }

    /// <summary>Deshace el último cambio de diseño del plano.</summary>
    public AsyncRelayCommand UndoPlanCommand { get; }

    /// <summary>Rehace el último cambio deshecho del plano.</summary>
    public AsyncRelayCommand RedoPlanCommand { get; }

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

            RaiseSpaceDetailProperties();
            RefreshCommandStates();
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

            if (_selected_plan_space is not null)
            {
                _selected_plan_space.IsSelected = false;
            }

            _selected_plan_space = value;
            if (_selected_plan_space is not null)
            {
                _selected_plan_space.IsSelected = true;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedPlanSpace));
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

    public SpaceOption? MoveTargetSpace
    {
        get => _move_target_space;
        set
        {
            if (SetProperty(ref _move_target_space, value))
            {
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
            var clamped_value = Math.Clamp(value, 0.25, 3.0);
            if (!SetProperty(ref _plan_zoom, clamped_value))
            {
                return;
            }

            ApplyPlanScale();
            OnPropertyChanged(nameof(PlanZoomLabel));
        }
    }

    public string PlanZoomLabel => $"{Math.Round(PlanZoom * 100)} %";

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

    public bool HasSelectedItem => SelectedItem is not null;

    public bool HasSelectedSpace => SelectedSpace is not null && SelectedItem is null;

    public bool IsDetailEmpty => !HasSelectedItem && !HasSelectedSpace;

    public bool HasPlanSpaces => PlanSpaces.Count > 0;

    public bool HasSelectedPlanSpace => SelectedPlanSpace is not null;

    public bool HasSpaceLots => SpaceLots.Count > 0;

    public bool IsSpaceTreeEmpty => SpaceTree.Count == 0;

    public bool IsSearchTextEmpty => string.IsNullOrWhiteSpace(SearchText);

    public bool IsSpaceFilterEmpty => string.IsNullOrWhiteSpace(SpaceFilterText);

    public bool HasItemPhoto => ItemPhoto is not null;

    public bool HasSearchResults => SearchResults.Count > 0;

    public string SpaceCountLabel => $"{_space_index.Count} espacio(s)";

    public string SelectedSpaceTitle => SelectedSpace?.Name ?? "Sin espacio seleccionado";

    public string SelectedSpaceTypeLabel =>
        SelectedSpace is null ? string.Empty : DisplayText.ForSpaceType(SelectedSpace.Type);

    public string SelectedSpaceDescription =>
        string.IsNullOrWhiteSpace(SelectedSpace?.Description) ? "Sin descripción" : SelectedSpace!.Description;

    public string SelectedSpaceDimensions =>
        SelectedSpace is null
            ? string.Empty
            : $"{DisplayText.ForQuantity(SelectedSpace.Width)} × {DisplayText.ForQuantity(SelectedSpace.Depth)} × {DisplayText.ForQuantity(SelectedSpace.Height)} cm";

    public string SelectedSpaceChildCount => SelectedSpace is null ? string.Empty : $"{PlanSpaces.Count} subespacio(s)";

    public string SelectedSpaceLotCount => $"{SpaceLots.Count} lote(s) de artículos";

    public string PlanEmptyMessage =>
        SelectedSpace is null
            ? "Selecciona un espacio en el árbol para ver su plano."
            : "Este espacio no tiene subespacios. Usa «＋ Espacio» para agregar uno.";

    public string PlanLevelLabel =>
        SelectedSpace is null ? string.Empty : $"Subespacios de {SelectedSpace.Name}";

    public bool HasPlanLevel => SelectedSpace is not null;

    /// <summary>
    /// Contorno del espacio padre que se está explorando. Se dibuja como fondo
    /// del plano para ver su forma y tamaño reales.
    /// </summary>
    public bool HasPlanContainer => SelectedSpace is not null;

    public double PlanContainerLeft => PlanLayoutCalculator.margin;

    public double PlanContainerTop => PlanLayoutCalculator.margin;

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

    public string ServerStatusLabel
    {
        get => _server_status;
        private set => SetProperty(ref _server_status, value);
    }

    public void SetServerStatus(string label) => ServerStatusLabel = label;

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
        var (level_id, highlight_id) = ResolveSearchTarget(primary_space_id);
        if (level_id is Guid target_level_id)
        {
            await SelectSpaceByIdInternalAsync(
                target_level_id,
                preserve_item: true,
                search_highlight_space_id: highlight_id);
        }

        StatusMessage = $"Artículo «{search_result.Name}» en {search_result.LocationPath}.";
    }

    /// <summary>
    /// Para resaltar el espacio que contiene el artículo hay que ver su nivel
    /// padre; si el espacio es la raíz, se muestra tal cual sin resaltado.
    /// </summary>
    private (Guid? LevelId, Guid? HighlightId) ResolveSearchTarget(Guid? space_id)
    {
        if (space_id is not Guid id || !_space_index.TryGetValue(id, out var node))
        {
            return (null, null);
        }

        return node.ParentId is Guid parent_id && _space_index.ContainsKey(parent_id)
            ? (parent_id, id)
            : (id, null);
    }

    private void ApplySearchHighlight(Guid? space_id)
    {
        _search_highlight_space_id = space_id;
        foreach (var plan_space in PlanSpaces)
        {
            plan_space.IsSearchResult = plan_space.Id == space_id;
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
        StatusMessage = exception.Message;
        _dialog_service.ShowError($"Ocurrió un error inesperado: {exception.Message}");
    }

    private async Task ToggleThemeAsync()
    {
        _theme_service.Toggle();
        OnPropertyChanged(nameof(ThemeButtonText));
        await SavePreferencesAsync();
    }

    private async Task OpenPreferencesAsync()
    {
        if (!_dialog_service.ShowPreferences())
        {
            return;
        }

        if (await LoadPreferencesAsync())
        {
            StatusMessage = "Preferencias actualizadas.";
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

    private void ChangePassword()
    {
        if (_dialog_service.ShowChangePassword())
        {
            StatusMessage = "Contraseña actualizada.";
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

    private void RebuildStorableSpaces()
    {
        StorableSpaces.Clear();
        foreach (var option in SpaceOptionsBuilder.Build(_space_tree_data).Where(option => option.CanStoreItems))
        {
            StorableSpaces.Add(option);
        }

        RefreshCommandStates();
    }

    private async Task SelectSpaceByIdInternalAsync(
        Guid space_id,
        bool preserve_item,
        CancellationToken cancellation_token = default,
        Guid? search_highlight_space_id = null)
    {
        var result = await _inventory_service.GetSpaceContentsAsync(space_id, cancellation_token);
        if (result.IsFailure)
        {
            StatusMessage = result.Error!.Message;
            return;
        }

        var contents = result.Value!;
        SelectedSpace = contents.Space;
        SelectTreeNode(space_id);

        var layout_result = await _inventory_service.GetSpaceLayoutAsync(space_id, cancellation_token);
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
        BuildPlan(contents.ChildSpaces, nested_spaces, search_highlight_space_id);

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
        Guid? search_highlight_space_id = null)
    {
        SelectedPlanSpace = null;
        _search_highlight_space_id = search_highlight_space_id;
        _plan_history.Clear();
        RaisePlanHistoryChanged();
        PlanSpaces.Clear();

        foreach (var geometry in PlanSpaceLayoutBuilder.Build(child_spaces))
        {
            AddPlanSpace(new PlanSpaceViewModel(geometry), search_highlight_space_id);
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

        UpdatePlanCanvasSize();
        RaisePlanContainerChanged();
    }

    private void AddPlanSpace(PlanSpaceViewModel plan_space, Guid? search_highlight_space_id)
    {
        plan_space.ApplyScale(PlanScale);
        plan_space.IsSearchResult = plan_space.Id == search_highlight_space_id;
        PlanSpaces.Add(plan_space);
    }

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
            space.ShapePoints);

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
    public void SelectPlanSpace(PlanSpaceViewModel? plan_space)
    {
        SelectedPlanSpace = plan_space;

        if (plan_space is null)
        {
            StatusMessage = "Ningún espacio seleccionado.";
            return;
        }

        StatusMessage =
            $"«{plan_space.Name}» seleccionado · {DisplayText.ForQuantity(plan_space.PositionX)} × {DisplayText.ForQuantity(plan_space.PositionZ)} cm · arrastra para mover.";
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
            _dialog_service.ShowError("Este espacio no admite subespacios. Selecciona otro nivel del árbol.");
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

        return await CreateSpaceFromEditorAsync(editor_result);
    }

    /// <summary>
    /// Amplía el lienzo mientras se arrastra un espacio para que no quede fuera
    /// del área visible. No encoge el lienzo durante el movimiento.
    /// </summary>
    public void EnsurePlanCanvasFits()
    {
        var (canvas_width, canvas_height) = PlanLayoutCalculator.CalculateCanvasSize(BuildPlanRectangles());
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
    public Task<bool> MovePlanSpaceAsync(
        PlanSpaceViewModel plan_space,
        decimal position_x_centimeters,
        decimal position_z_centimeters)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        return SavePlanLayoutAsync(
            plan_space,
            position_x_centimeters,
            position_z_centimeters,
            plan_space.WidthCentimeters,
            plan_space.DepthCentimeters,
            plan_space.RotationYDegrees,
            $"movido a {DisplayText.ForQuantity(position_x_centimeters)} × {DisplayText.ForQuantity(position_z_centimeters)} cm");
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

    /// <summary>Guarda el giro del espacio redondeado a los pasos del plano.</summary>
    public Task<bool> RotatePlanSpaceAsync(
        PlanSpaceViewModel plan_space,
        decimal rotation_y_degrees)
    {
        ArgumentNullException.ThrowIfNull(plan_space);
        return SavePlanLayoutAsync(
            plan_space,
            plan_space.PositionX,
            plan_space.PositionZ,
            plan_space.WidthCentimeters,
            plan_space.DepthCentimeters,
            rotation_y_degrees,
            $"rotado a {DisplayText.ForQuantity(rotation_y_degrees)}°");
    }

    private async Task<bool> SavePlanLayoutAsync(
        PlanSpaceViewModel plan_space,
        decimal position_x_centimeters,
        decimal position_z_centimeters,
        decimal width_centimeters,
        decimal depth_centimeters,
        decimal rotation_y_degrees,
        string action_description,
        bool record_history = true)
    {
        var previous_layout = plan_space.CommittedLayout;
        Result<long> result;
        try
        {
            result = await _inventory_service.UpdateSpaceAsync(new UpdateSpaceCommand(
                plan_space.Id,
                plan_space.Name,
                PositionX: Math.Round(position_x_centimeters, 2),
                PositionZ: Math.Round(position_z_centimeters, 2),
                Width: Math.Round(width_centimeters, 2),
                Depth: Math.Round(depth_centimeters, 2),
                RotationYDegrees: rotation_y_degrees,
                ExpectedVersion: plan_space.Version));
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
        UpdatePlanCanvasSize();
        StatusMessage = $"Espacio «{plan_space.Name}» {action_description}.";

        if (record_history)
        {
            var current_layout = plan_space.CommittedLayout;
            if (previous_layout != current_layout)
            {
                _plan_history.Record(new PlanLayoutCommand(
                    previous_layout,
                    current_layout,
                    ApplyPlanLayoutSnapshotAsync));
                RaisePlanHistoryChanged();
            }
        }

        return true;
    }

    private async Task UndoPlanAsync()
    {
        if (await _plan_history.UndoAsync())
        {
            RaisePlanHistoryChanged();
        }
    }

    private async Task RedoPlanAsync()
    {
        if (await _plan_history.RedoAsync())
        {
            RaisePlanHistoryChanged();
        }
    }

    /// <summary>
    /// Aplica un diseño guardado desde la pila de deshacer o rehacer, sin
    /// volver a registrar el cambio en el historial.
    /// </summary>
    private async Task<bool> ApplyPlanLayoutSnapshotAsync(PlanLayoutSnapshot snapshot)
    {
        var plan_space = PlanSpaces.FirstOrDefault(candidate => candidate.Id == snapshot.SpaceId);
        if (plan_space is null)
        {
            StatusMessage = "El espacio ya no está en el nivel actual.";
            return false;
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
    }

    private void ApplyPlanScale()
    {
        foreach (var plan_space in PlanSpaces)
        {
            plan_space.ApplyScale(PlanScale);
        }

        UpdatePlanCanvasSize();
        RaisePlanContainerChanged();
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
        var (canvas_width, canvas_height) = PlanLayoutCalculator.CalculateCanvasSize(BuildPlanRectangles());
        PlanCanvasWidth = Math.Max(600, canvas_width);
        PlanCanvasHeight = Math.Max(360, canvas_height);
        UpdatePlanGrid();
    }

    private List<PlanPixelRect> BuildPlanRectangles()
    {
        var rectangles = PlanSpaces
            .Select(plan_space => new PlanPixelRect(plan_space.Left, plan_space.Top, plan_space.Width, plan_space.Height))
            .ToList();

        if (HasPlanContainer)
        {
            rectangles.Add(new PlanPixelRect(
                PlanContainerLeft,
                PlanContainerTop,
                PlanContainerWidth,
                PlanContainerHeight));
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

    private async Task GoUpAsync()
    {
        if (SelectedSpace?.ParentId is Guid parent_id)
        {
            await SelectSpaceByIdInternalAsync(parent_id, preserve_item: false);
        }
    }

    private async Task AddItemAsync()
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

        var default_space_id = SelectedSpace is not null && SpaceOptionsBuilder.IsStorable(SelectedSpace.Type)
            ? SelectedSpace.Id
            : StorableSpaces[0].Id;

        var editor_result = _dialog_service.ShowItemEditor(new ItemEditorContext(
            Categories.ToList(),
            StorableSpaces.ToList(),
            default_space_id,
            IsEdit: false,
            ExistingItem: null,
            DefaultUnit: _preferences?.DefaultUnit ?? UnitOfMeasure.Unit));

        if (editor_result is null)
        {
            return;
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
            return;
        }

        await RefreshTreeAsync();
        await SelectSpaceByIdInternalAsync(editor_result.SpaceId, preserve_item: false);
        await LoadItemDetailAsync(result.Value, string.Empty);
        StatusMessage = $"Artículo «{editor_result.Name}» creado.";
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
            editor_result.ExtraData ?? current_item.ExtraData));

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
        if (!_dialog_service.Confirm(
                "Eliminar artículo",
                $"¿Eliminar «{item_name}»? Esta acción no se puede deshacer.\n\nSi tiene stock activo, primero debes retirarlo."))
        {
            return;
        }

        var result = await _inventory_service.DeleteItemAsync(item_id);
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

        await ReloadItemAndSpaceAsync(destination.Id);
        StatusMessage = $"Artículo movido a «{destination.DisplayName}».";
    }

    /// <summary>
    /// Mueve todos los lotes activos de un artículo al espacio del plano donde
    /// se ha soltado, sin cambiar el nivel que se está viendo.
    /// </summary>
    public async Task<bool> MoveItemToPlanSpaceAsync(PlanSpaceViewModel target_space, Guid item_id)
    {
        ArgumentNullException.ThrowIfNull(target_space);

        if (!target_space.AcceptsItems)
        {
            StatusMessage = $"«{target_space.Name}» no puede almacenar artículos.";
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

        if (active_lots.All(lot => lot.SpaceId == target_space.Id))
        {
            StatusMessage = $"«{detail.Item.Name}» ya está en «{target_space.Name}».";
            return false;
        }

        if (!_dialog_service.Confirm(
                "Mover artículo",
                $"¿Mover todos los lotes de «{detail.Item.Name}» a «{target_space.Name}»?"))
        {
            StatusMessage = "Movimiento cancelado.";
            return false;
        }

        var result = await _inventory_service.MoveItemAsync(new MoveItemCommand(
            item_id,
            target_space.Id));
        if (result.IsFailure)
        {
            _dialog_service.ShowError(result.Error!.Message);
            StatusMessage = result.Error.Message;
            return false;
        }

        IsSearchOpen = false;
        await ReloadAfterPlanDropAsync(item_id);
        StatusMessage = $"«{detail.Item.Name}» movido a «{target_space.Name}».";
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

    private async Task AddSpaceAsync()
    {
        var parent_space = SelectedSpace;
        var allowed_types = SpaceOptionsBuilder.GetAllowedChildTypes(parent_space?.Type);
        if (allowed_types.Count == 0)
        {
            _dialog_service.ShowError("Este espacio no admite subespacios. Selecciona otro nivel del árbol.");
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

        await CreateSpaceFromEditorAsync(editor_result);
    }

    private async Task<Guid?> CreateSpaceFromEditorAsync(SpaceEditorResult editor_result)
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

        await RefreshTreeAsync();
        await SelectSpaceByIdInternalAsync(result.Value, preserve_item: false);
        StatusMessage = $"Espacio «{editor_result.Name}» creado.";
        return result.Value;
    }

    private async Task EditSpaceAsync()
    {
        if (SelectedSpace is null)
        {
            return;
        }

        var current_space = SelectedSpace;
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

        var update_result = await _inventory_service.UpdateSpaceAsync(new UpdateSpaceCommand(
            current_space.Id,
            editor_result.Name,
            editor_result.Description,
            editor_result.PositionX,
            null,
            editor_result.PositionZ,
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
        if (editor_result.ParentId != current_space.ParentId)
        {
            var move_result = await _inventory_service.MoveSpaceAsync(
                new MoveSpaceCommand(current_space.Id, editor_result.ParentId));

            if (move_result.IsFailure)
            {
                _dialog_service.ShowError(move_result.Error!.Message);
                StatusMessage = move_result.Error.Message;
                await RefreshTreeAsync();
                await SelectSpaceByIdInternalAsync(current_space.Id, preserve_item: false);
                return;
            }

            moved = true;
        }

        await RefreshTreeAsync();
        await SelectSpaceByIdInternalAsync(current_space.Id, preserve_item: false);
        StatusMessage = moved
            ? $"Espacio «{editor_result.Name}» actualizado y movido."
            : $"Espacio «{editor_result.Name}» actualizado.";
    }

    private async Task DeleteSpaceAsync()
    {
        if (SelectedSpace is null)
        {
            return;
        }

        var space_id = SelectedSpace.Id;
        var space_name = SelectedSpace.Name;
        var parent_id = SelectedSpace.ParentId;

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

        await RefreshTreeAsync();
        var next_space_id = parent_id is Guid parent && _space_index.ContainsKey(parent)
            ? parent
            : SpaceTree.FirstOrDefault()?.Id;

        if (next_space_id is Guid next_id)
        {
            await SelectSpaceByIdInternalAsync(next_id, preserve_item: false);
        }
        else
        {
            SelectedSpace = null;
            SelectedItem = null;
            PlanSpaces.Clear();
            Breadcrumbs.Clear();
            SpaceLots.Clear();
        }

        StatusMessage = $"Espacio «{space_name}» eliminado.";
    }

    private async Task OpenSpaceLotItemAsync()
    {
        if (SelectedSpaceLot is null || SelectedSpace is null)
        {
            return;
        }

        await LoadItemDetailAsync(
            SelectedSpaceLot.ItemId,
            BuildLocationPathForSpaceId(SelectedSpace.Id));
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
        OnPropertyChanged(nameof(SelectedSpaceTitle));
        OnPropertyChanged(nameof(SelectedSpaceTypeLabel));
        OnPropertyChanged(nameof(SelectedSpaceDescription));
        OnPropertyChanged(nameof(SelectedSpaceDimensions));
        OnPropertyChanged(nameof(SelectedSpaceChildCount));
        OnPropertyChanged(nameof(SelectedSpaceLotCount));
        OnPropertyChanged(nameof(PlanLevelLabel));
        OnPropertyChanged(nameof(HasPlanLevel));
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
