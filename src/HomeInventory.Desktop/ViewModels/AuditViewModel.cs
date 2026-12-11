using System.Collections.ObjectModel;
using System.Globalization;
using HomeInventory.Application.Audit;
using HomeInventory.Application.Common;
using HomeInventory.Application.Households;
using HomeInventory.Desktop.Mvvm;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>Opción de un filtro del visor; <c>Value</c> nulo significa «todos».</summary>
public sealed record AuditFilterOption<T>(T? Value, string Label);

/// <summary>
/// Visor de auditoría: lista los cambios del hogar con filtros por fecha,
/// tipo de entidad, usuario y texto. Solo lo abre un administrador.
/// </summary>
public sealed class AuditViewModel : ObservableObject
{
    private readonly Func<ListAuditEntriesQuery, CancellationToken, Task<Result<IReadOnlyList<AuditEntryDto>>>> _load_entries;
    private readonly Func<CancellationToken, Task<Result<IReadOnlyList<HouseholdMemberDto>>>> _load_members;
    private AuditFilterOption<string> _selected_entity_type;
    private AuditFilterOption<Guid?> _selected_user;
    private DateTime? _from_date;
    private DateTime? _to_date;
    private string _search_text = string.Empty;
    private AuditRowViewModel? _selected_entry;
    private string _count_label = string.Empty;
    private string _error_message = string.Empty;
    private bool _has_more;

    public AuditViewModel(
        Func<ListAuditEntriesQuery, CancellationToken, Task<Result<IReadOnlyList<AuditEntryDto>>>> load_entries,
        Func<CancellationToken, Task<Result<IReadOnlyList<HouseholdMemberDto>>>> load_members)
    {
        _load_entries = load_entries ?? throw new ArgumentNullException(nameof(load_entries));
        _load_members = load_members ?? throw new ArgumentNullException(nameof(load_members));

        EntityTypes =
        [
            new AuditFilterOption<string>(null, "Todo"),
            .. AuditNames.EntityTypes
                .Select(type => new AuditFilterOption<string>(type, AuditNames.EntityType(type)))
                .OrderBy(option => option.Label, StringComparer.CurrentCulture)
        ];
        _selected_entity_type = EntityTypes[0];
        Users = [new AuditFilterOption<Guid?>(null, "Todos")];
        _selected_user = Users[0];

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, on_error: ShowException);
        ClearFiltersCommand = new AsyncRelayCommand(ClearFiltersAsync, on_error: ShowException);
        LoadMoreCommand = new AsyncRelayCommand(LoadMoreAsync, () => HasMore, ShowException);
    }

    /// <summary>Cantidad de cambios que se piden por vez; «Cargar más» trae la siguiente tanda.</summary>
    public static int PageSize => ListAuditEntriesHandler.default_limit;

    /// <summary>Hay cambios más viejos que todavía no se cargaron.</summary>
    public bool HasMore
    {
        get => _has_more;
        private set
        {
            if (SetProperty(ref _has_more, value))
            {
                LoadMoreCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public AsyncRelayCommand LoadMoreCommand { get; }

    public IReadOnlyList<AuditFilterOption<string>> EntityTypes { get; }

    public ObservableCollection<AuditFilterOption<Guid?>> Users { get; }

    public ObservableCollection<AuditRowViewModel> Entries { get; } = [];

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand ClearFiltersCommand { get; }

    public AuditFilterOption<string> SelectedEntityType
    {
        get => _selected_entity_type;
        set => SetProperty(ref _selected_entity_type, value ?? EntityTypes[0]);
    }

    public AuditFilterOption<Guid?> SelectedUser
    {
        get => _selected_user;
        set => SetProperty(ref _selected_user, value ?? Users[0]);
    }

    public DateTime? FromDate
    {
        get => _from_date;
        set => SetProperty(ref _from_date, value);
    }

    public DateTime? ToDate
    {
        get => _to_date;
        set => SetProperty(ref _to_date, value);
    }

    public string SearchText
    {
        get => _search_text;
        set => SetProperty(ref _search_text, value ?? string.Empty);
    }

    public AuditRowViewModel? SelectedEntry
    {
        get => _selected_entry;
        set
        {
            if (SetProperty(ref _selected_entry, value))
            {
                OnPropertyChanged(nameof(HasSelection));
            }
        }
    }

    public bool HasSelection => _selected_entry is not null;

    public bool IsEmpty => Entries.Count == 0;

    public string CountLabel
    {
        get => _count_label;
        private set => SetProperty(ref _count_label, value);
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

    public bool HasError => !string.IsNullOrEmpty(_error_message);

    public async Task InitializeAsync(CancellationToken cancellation_token = default)
    {
        var members = await _load_members(cancellation_token);
        if (members.IsSuccess)
        {
            foreach (var member in members.Value!.OrderBy(member => member.DisplayName, StringComparer.CurrentCulture))
            {
                Users.Add(new AuditFilterOption<Guid?>(member.Id, member.DisplayName));
            }
        }

        await RefreshAsync();
    }

    /// <summary>Arma la consulta con los filtros elegidos; las fechas cuentan el día completo en hora local.</summary>
    public ListAuditEntriesQuery BuildQuery() => new(
        FromUtc: FromDate is { } from_date ? new DateTimeOffset(from_date.Date, TimeZoneInfo.Local.GetUtcOffset(from_date.Date)).ToUniversalTime() : null,
        ToUtc: ToDate is { } to_date ? new DateTimeOffset(to_date.Date.AddDays(1).AddTicks(-1), TimeZoneInfo.Local.GetUtcOffset(to_date.Date)).ToUniversalTime() : null,
        EntityType: SelectedEntityType.Value,
        UserId: SelectedUser.Value,
        Text: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim());

    public async Task RefreshAsync()
    {
        ErrorMessage = string.Empty;
        if (FromDate is { } from_date && ToDate is { } to_date && from_date.Date > to_date.Date)
        {
            ErrorMessage = "La fecha «desde» no puede ser posterior a «hasta».";
            return;
        }

        Entries.Clear();
        HasMore = false;
        await LoadPageAsync();
        SelectedEntry = Entries.FirstOrDefault();
    }

    /// <summary>Agrega la siguiente tanda de cambios más viejos al final de la lista.</summary>
    private async Task LoadMoreAsync()
    {
        if (HasMore)
        {
            await LoadPageAsync();
        }
    }

    /// <summary>
    /// Pide una tanda a partir de lo ya cargado. Se pide un registro de más
    /// solo para saber si quedan cambios más viejos sin mostrar.
    /// </summary>
    private async Task LoadPageAsync()
    {
        var query = BuildQuery() with { Offset = Entries.Count, Limit = PageSize + 1 };
        var result = await _load_entries(query, CancellationToken.None);
        if (result.IsFailure)
        {
            ErrorMessage = result.Error!.Message;
            return;
        }

        foreach (var entry in result.Value!.Take(PageSize))
        {
            Entries.Add(new AuditRowViewModel(entry));
        }

        HasMore = result.Value!.Count > PageSize;
        CountLabel = Entries.Count switch
        {
            0 => "Sin cambios registrados",
            1 => "1 cambio",
            _ when HasMore => $"{Entries.Count} cambios más recientes",
            _ => $"{Entries.Count} cambios"
        };
        OnPropertyChanged(nameof(IsEmpty));
    }

    private async Task ClearFiltersAsync()
    {
        SelectedEntityType = EntityTypes[0];
        SelectedUser = Users[0];
        FromDate = null;
        ToDate = null;
        SearchText = string.Empty;
        await RefreshAsync();
    }

    private void ShowException(Exception exception) => ErrorMessage = exception.Message;
}

/// <summary>Fila del visor de auditoría con sus textos ya formateados.</summary>
public sealed class AuditRowViewModel
{
    public AuditRowViewModel(AuditEntryDto entry)
    {
        Entry = entry ?? throw new ArgumentNullException(nameof(entry));
        OccurredLabel = entry.OccurredAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.CurrentCulture);
        EntityLabel = string.IsNullOrWhiteSpace(entry.EntityName)
            ? entry.EntityTypeName
            : $"{entry.EntityTypeName} · {entry.EntityName}";
        Changes = entry.Changes
            .Select(change => new AuditChangeRow(
                AuditNames.Field(change.Field),
                change.OldValue ?? "—",
                change.NewValue ?? "—"))
            .ToList();
    }

    public AuditEntryDto Entry { get; }

    public string OccurredLabel { get; }

    public string UserName => Entry.UserName;

    public string ActionName => Entry.ActionName;

    public string EntityLabel { get; }

    public string Summary => string.IsNullOrEmpty(Entry.Summary) ? "Sin detalle de campos." : Entry.Summary;

    public IReadOnlyList<AuditChangeRow> Changes { get; }

    public bool HasChanges => Changes.Count > 0;
}

/// <summary>Un campo cambiado tal como se muestra en el detalle.</summary>
public sealed record AuditChangeRow(string Field, string OldValue, string NewValue);
