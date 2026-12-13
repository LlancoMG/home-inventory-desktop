using System.Collections.ObjectModel;
using System.Globalization;
using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Application.Search;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Items;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>Filtro por estado del listado de artículos.</summary>
public enum ItemsBrowserFilter
{
    All,
    ExpiringSoon,
    LowStock,
    OutOfStock
}

/// <summary>Opción del filtro de categoría; <c>Id</c> nulo significa «todas».</summary>
public sealed record ItemCategoryOption(Guid? Id, string Label);

/// <summary>
/// Panel «Artículos»: todos los artículos del hogar con filtros por estado
/// (por vencer, stock bajo, sin stock), categoría y texto. Elegir uno lo
/// devuelve en <see cref="PickedItem"/> para ubicarlo en el plano.
/// </summary>
public sealed class ItemsBrowserViewModel : ObservableObject
{
    private readonly IInventoryService _inventory_service;
    private readonly IClock _clock;
    private IReadOnlyList<ItemBrowserRowViewModel> _all_rows = [];
    private ItemsBrowserFilter _filter = ItemsBrowserFilter.All;
    private ItemCategoryOption _selected_category;
    private string _search_text = string.Empty;
    private string _error_message = string.Empty;
    private bool _is_loading;

    public ItemsBrowserViewModel(IInventoryService inventory_service, IClock? clock = null)
    {
        _inventory_service = inventory_service ?? throw new ArgumentNullException(nameof(inventory_service));
        _clock = clock ?? new SystemClock();
        Categories = [new ItemCategoryOption(null, "Todas las categorías")];
        _selected_category = Categories[0];
        RefreshCommand = new AsyncRelayCommand(LoadAsync, on_error: ShowException);
        OpenItemCommand = new RelayCommand<ItemBrowserRowViewModel>(OpenItem);
        ClearFiltersCommand = new RelayCommand(ClearFilters);
        SpaceFilter.TargetChanged += _ => ApplyFilters();
    }

    /// <summary>
    /// Filtro por espacio por niveles, igual que «Mover a otro espacio»: elegir
    /// una habitación muestra también lo que hay en sus muebles y cajas.
    /// </summary>
    public MoveDestinationPicker SpaceFilter { get; } = new("Todos los espacios", "Todo «{0}»");

    /// <summary>Se eligió un artículo: el panel debe cerrarse.</summary>
    public event EventHandler? ItemPicked;

    public ObservableCollection<ItemBrowserRowViewModel> Rows { get; } = [];

    public ObservableCollection<ItemCategoryOption> Categories { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public RelayCommand<ItemBrowserRowViewModel> OpenItemCommand { get; }

    public RelayCommand ClearFiltersCommand { get; }

    public ItemBrowserRowViewModel? PickedItem { get; private set; }

    public ItemsBrowserFilter Filter
    {
        get => _filter;
        set
        {
            if (SetProperty(ref _filter, value))
            {
                OnPropertyChanged(nameof(IsAllFilter));
                OnPropertyChanged(nameof(IsExpiringFilter));
                OnPropertyChanged(nameof(IsLowStockFilter));
                OnPropertyChanged(nameof(IsOutOfStockFilter));
                ApplyFilters();
            }
        }
    }

    public bool IsAllFilter
    {
        get => _filter == ItemsBrowserFilter.All;
        set => SetFilterFromChip(value, ItemsBrowserFilter.All);
    }

    public bool IsExpiringFilter
    {
        get => _filter == ItemsBrowserFilter.ExpiringSoon;
        set => SetFilterFromChip(value, ItemsBrowserFilter.ExpiringSoon);
    }

    public bool IsLowStockFilter
    {
        get => _filter == ItemsBrowserFilter.LowStock;
        set => SetFilterFromChip(value, ItemsBrowserFilter.LowStock);
    }

    public bool IsOutOfStockFilter
    {
        get => _filter == ItemsBrowserFilter.OutOfStock;
        set => SetFilterFromChip(value, ItemsBrowserFilter.OutOfStock);
    }

    public ItemCategoryOption SelectedCategory
    {
        get => _selected_category;
        set
        {
            if (SetProperty(ref _selected_category, value ?? Categories[0]))
            {
                ApplyFilters();
            }
        }
    }

    public string SearchText
    {
        get => _search_text;
        set
        {
            if (SetProperty(ref _search_text, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(IsSearchTextEmpty));
                ApplyFilters();
            }
        }
    }

    public bool IsSearchTextEmpty => _search_text.Length == 0;

    public int AllCount { get; private set; }

    public int ExpiringCount { get; private set; }

    public int LowStockCount { get; private set; }

    public int OutOfStockCount { get; private set; }

    public bool HasExpiring => ExpiringCount > 0;

    public bool HasOutOfStock => OutOfStockCount > 0;

    public string CountLabel => Rows.Count switch
    {
        0 => "Ningún artículo",
        1 => "1 artículo",
        var count => $"{count.ToString("N0", CultureInfo.CurrentCulture)} artículos"
    };

    public bool IsEmpty => !_is_loading && Rows.Count == 0;

    /// <summary>El hogar no tiene artículos (no es un filtro sin coincidencias).</summary>
    public bool HasNoItems => !_is_loading && _all_rows.Count == 0;

    /// <summary>Hay artículos, pero ninguno pasa los filtros.</summary>
    public bool HasNoMatches => IsEmpty && !HasNoItems;

    public bool IsLoading
    {
        get => _is_loading;
        private set
        {
            if (SetProperty(ref _is_loading, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(HasNoItems));
                OnPropertyChanged(nameof(HasNoMatches));
            }
        }
    }

    public string ErrorMessage
    {
        get => _error_message;
        private set
        {
            if (SetProperty(ref _error_message, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => _error_message.Length > 0;

    public async Task InitializeAsync(CancellationToken cancellation_token = default)
    {
        var categories = await _inventory_service.GetCategoriesAsync(cancellation_token);
        if (categories.IsSuccess)
        {
            foreach (var category in categories.Value!.OrderBy(category => category.Name, StringComparer.CurrentCulture))
            {
                Categories.Add(new ItemCategoryOption(category.Id, category.Name));
            }
        }

        var tree = await _inventory_service.GetSpaceTreeAsync(cancellation_token);
        if (tree.IsSuccess)
        {
            SpaceFilter.SetTree(tree.Value!);
        }

        SpaceFilter.Show(null);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var result = await _inventory_service.ListItemsAsync();
            if (result.IsFailure)
            {
                ErrorMessage = result.Error!.Message;
                return;
            }

            ErrorMessage = string.Empty;
            var today = DateOnly.FromDateTime(_clock.UtcNow.LocalDateTime);
            _all_rows = result.Value!.Select(row => new ItemBrowserRowViewModel(row, today)).ToList();
        }
        finally
        {
            IsLoading = false;
            ApplyFilters();
        }
    }

    private void ApplyFilters()
    {
        var search_text = _search_text.Trim();
        var base_rows = _all_rows
            .Where(row => _selected_category.Id is not Guid category_id || row.CategoryId == category_id)
            .Where(row => SpaceFilter.TargetSpaceId is not Guid space_id || row.IsIn(space_id))
            .Where(row => search_text.Length == 0 || row.Matches(search_text))
            .ToList();

        AllCount = base_rows.Count;
        ExpiringCount = base_rows.Count(row => row.IsExpiringSoon);
        LowStockCount = base_rows.Count(row => row.IsLowStock);
        OutOfStockCount = base_rows.Count(row => row.IsOutOfStock);

        var visible_rows = _filter switch
        {
            ItemsBrowserFilter.ExpiringSoon => base_rows
                .Where(row => row.IsExpiringSoon)
                .OrderBy(row => row.NearestExpiry),
            ItemsBrowserFilter.LowStock => base_rows.Where(row => row.IsLowStock),
            ItemsBrowserFilter.OutOfStock => base_rows.Where(row => row.IsOutOfStock),
            _ => base_rows.AsEnumerable()
        };

        Rows.Clear();
        foreach (var row in visible_rows)
        {
            Rows.Add(row);
        }

        OnPropertyChanged(nameof(AllCount));
        OnPropertyChanged(nameof(ExpiringCount));
        OnPropertyChanged(nameof(LowStockCount));
        OnPropertyChanged(nameof(OutOfStockCount));
        OnPropertyChanged(nameof(HasExpiring));
        OnPropertyChanged(nameof(HasOutOfStock));
        OnPropertyChanged(nameof(CountLabel));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(HasNoMatches));
    }

    private void SetFilterFromChip(bool is_checked, ItemsBrowserFilter filter)
    {
        if (is_checked)
        {
            Filter = filter;
        }
    }

    private void ClearFilters()
    {
        _search_text = string.Empty;
        _selected_category = Categories[0];
        SpaceFilter.Show(null);
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(IsSearchTextEmpty));
        OnPropertyChanged(nameof(SelectedCategory));
        if (_filter == ItemsBrowserFilter.All)
        {
            ApplyFilters();
        }
        else
        {
            Filter = ItemsBrowserFilter.All;
        }
    }

    private void OpenItem(ItemBrowserRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        PickedItem = row;
        ItemPicked?.Invoke(this, EventArgs.Empty);
    }

    private void ShowException(Exception exception)
    {
        IsLoading = false;
        ErrorMessage = $"No se pudieron cargar los artículos: {exception.Message}";
    }
}

/// <summary>Fila del panel de artículos con sus textos ya preparados.</summary>
public sealed class ItemBrowserRowViewModel
{
    private readonly ItemListRowDto _row;
    private readonly DateOnly _today;

    public ItemBrowserRowViewModel(ItemListRowDto row, DateOnly today)
    {
        _row = row ?? throw new ArgumentNullException(nameof(row));
        _today = today;
    }

    public Guid ItemId => _row.ItemId;

    public string Name => _row.Name;

    public Guid CategoryId => _row.CategoryId;

    public string CategoryName => _row.CategoryName;

    public string LocationPath => _row.LocationPath;

    /// <summary>Tiene stock guardado en ese espacio o en algo que está dentro.</summary>
    public bool IsIn(Guid space_id) => _row.ContainingSpaceIds?.Contains(space_id) == true;

    public string LocationLabel => _row.LocationPath.Length > 0 ? _row.LocationPath : "Sin ubicación";

    public DateOnly? NearestExpiry => _row.NearestExpiry;

    public bool IsExpiringSoon => _row.IsExpiringSoon;

    public bool IsLowStock => _row.IsLowStock;

    public bool IsOutOfStock => _row.IsOutOfStock;

    public bool IsExpired => _row.NearestExpiry is { } expiry && expiry < _today;

    /// <summary>Hay algo que atender: se muestra la etiqueta de estado.</summary>
    public bool HasStatus => IsExpiringSoon || IsLowStock || IsOutOfStock;

    /// <summary>Vencido o sin stock: la etiqueta va en rojo en lugar de ámbar.</summary>
    public bool IsCritical => IsExpired || IsOutOfStock;

    public string QuantityLabel
    {
        get
        {
            var unit_label = DisplayText.ForUnit(_row.Unit);
            // «unidad» y «paquete» se escriben en plural; las abreviaturas no.
            if (_row.TotalQuantity != 1 && _row.Unit is UnitOfMeasure.Unit or UnitOfMeasure.Package)
            {
                unit_label += _row.Unit == UnitOfMeasure.Unit ? "es" : "s";
            }

            return $"{DisplayText.ForQuantity(_row.TotalQuantity)} {unit_label}";
        }
    }

    public string StatusLabel
    {
        get
        {
            if (IsOutOfStock)
            {
                return "Sin stock";
            }

            if (IsExpiringSoon && _row.NearestExpiry is { } expiry)
            {
                var days = expiry.DayNumber - _today.DayNumber;
                return days switch
                {
                    < -1 => $"Vencido hace {-days} días",
                    -1 => "Venció ayer",
                    0 => "Vence hoy",
                    1 => "Vence mañana",
                    _ => $"Vence en {days} días"
                };
            }

            return IsLowStock
                ? $"Stock bajo · mín. {DisplayText.ForQuantity(_row.MinimumStock)}"
                : string.Empty;
        }
    }

    /// <summary>Datos para ubicarlo en el plano igual que un resultado de la búsqueda.</summary>
    public SearchResultDto ToSearchResult() => new(
        _row.ItemId,
        _row.Name,
        _row.CategoryName,
        _row.LocationPath,
        _row.TotalQuantity,
        _row.Unit);

    public bool Matches(string search_text) =>
        _row.Name.Contains(search_text, StringComparison.CurrentCultureIgnoreCase)
        || _row.CategoryName.Contains(search_text, StringComparison.CurrentCultureIgnoreCase)
        || _row.LocationPath.Contains(search_text, StringComparison.CurrentCultureIgnoreCase);
}
