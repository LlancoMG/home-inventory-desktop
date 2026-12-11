using System.Collections.ObjectModel;
using System.Globalization;
using HomeInventory.Application.Common;
using HomeInventory.Application.Loans;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Loans;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Estado de la pantalla «Lo que presté»: listado con estado calculado, alta
/// de préstamos, contactos y devoluciones al espacio elegido.
/// </summary>
public sealed class LoansViewModel : ObservableObject
{
    private readonly IInventoryService _inventory_service;
    private readonly IClock _clock;
    private readonly List<RelayCommandBase> _commands = [];

    private IReadOnlyList<LoanDto> _all_loans = [];
    private readonly Func<string, string, bool> _confirm;
    private LoanFilterOption? _selected_filter;
    private LoanRowViewModel? _selected_loan;
    private LendableLotOption? _selected_lot;
    private ContactDto? _selected_contact;
    private SpaceOption? _selected_destination_space;
    private string _quantity_text = "1";
    private DateTime? _expected_return_date;
    private string _notes_text = string.Empty;
    private string _contact_name_text = string.Empty;
    private string _contact_phone_text = string.Empty;
    private bool _is_busy;
    private string _status_message = "Listo.";
    private string _error_message = string.Empty;
    private bool _has_changes;
    private bool _is_lend_form_open;
    private bool _is_new_contact_open;
    private bool _is_return_open;
    private int _open_count;
    private int _overdue_count;
    private int _returned_count;

    public LoansViewModel(
        IInventoryService inventory_service,
        IClock? clock = null,
        Func<string, string, bool>? confirm = null)
    {
        _inventory_service = inventory_service ?? throw new ArgumentNullException(nameof(inventory_service));
        _clock = clock ?? new SystemClock();
        _confirm = confirm ?? ((_, _) => true);

        Filters =
        [
            new LoanFilterOption("Todos", null),
            new LoanFilterOption("Vigentes", LoanStatus.Open),
            new LoanFilterOption("Vencidos", LoanStatus.Overdue),
            new LoanFilterOption("Devueltos", LoanStatus.Returned)
        ];
        _selected_filter = Filters[0];
        _expected_return_date = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime)
            .AddDays(7)
            .ToDateTime(TimeOnly.MinValue);

        RefreshCommand = Register(new AsyncRelayCommand(RefreshAsync, () => !IsBusy, HandleCommandError));
        LendCommand = Register(new AsyncRelayCommand(
            LendAsync,
            () => !IsBusy && SelectedLot is not null && SelectedContact is not null,
            HandleCommandError));
        ReturnSelectedCommand = Register(new AsyncRelayCommand(
            ReturnSelectedAsync,
            () => !IsBusy && SelectedLoan is { CanReturn: true } && SelectedDestinationSpace is not null,
            HandleCommandError));
        CreateContactCommand = Register(new AsyncRelayCommand(
            CreateContactAsync,
            () => !IsBusy && !string.IsNullOrWhiteSpace(ContactNameText),
            HandleCommandError));
        ToggleLendFormCommand = Register(new RelayCommand(() => IsLendFormOpen = !IsLendFormOpen));
        ToggleNewContactCommand = Register(new RelayCommand(() => IsNewContactOpen = !IsNewContactOpen));
        BeginReturnCommand = Register(new AsyncRelayCommand<LoanRowViewModel>(
            BeginReturnAsync,
            loan => loan is { CanReturn: true },
            HandleCommandError));
        CancelReturnCommand = Register(new RelayCommand(() => IsReturnOpen = false));
        SetReturnInDaysCommand = Register(new RelayCommand<string>(SetReturnInDays));
        DeleteLoanCommand = Register(new AsyncRelayCommand<LoanRowViewModel>(
            DeleteLoanAsync,
            loan => !IsBusy && loan is { IsReturned: true },
            HandleCommandError));
        DeleteAllReturnedCommand = Register(new AsyncRelayCommand(
            DeleteAllReturnedAsync,
            () => !IsBusy && ReturnedCount > 0,
            HandleCommandError));
    }

    public ObservableCollection<LoanRowViewModel> Loans { get; } = [];

    public ObservableCollection<ContactDto> Contacts { get; } = [];

    public ObservableCollection<LendableLotOption> LendableLots { get; } = [];

    public ObservableCollection<SpaceOption> DestinationSpaces { get; } = [];

    public IReadOnlyList<LoanFilterOption> Filters { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand LendCommand { get; }

    public AsyncRelayCommand ReturnSelectedCommand { get; }

    public AsyncRelayCommand CreateContactCommand { get; }

    /// <summary>Muestra u oculta el formulario «Prestar un artículo».</summary>
    public RelayCommand ToggleLendFormCommand { get; }

    /// <summary>Muestra u oculta los campos para crear un contacto.</summary>
    public RelayCommand ToggleNewContactCommand { get; }

    /// <summary>Botón «Devolver» de una tarjeta: elige el préstamo y abre la confirmación.</summary>
    public AsyncRelayCommand<LoanRowViewModel> BeginReturnCommand { get; }

    public RelayCommand CancelReturnCommand { get; }

    /// <summary>Atajos de fecha de devolución (parámetro: días desde hoy).</summary>
    public RelayCommand<string> SetReturnInDaysCommand { get; }

    /// <summary>Papelera de una tarjeta devuelta: la quita de la lista, con confirmación.</summary>
    public AsyncRelayCommand<LoanRowViewModel> DeleteLoanCommand { get; }

    /// <summary>«Borrar devueltos»: quita todos los préstamos ya devueltos, con confirmación.</summary>
    public AsyncRelayCommand DeleteAllReturnedCommand { get; }

    public bool IsLendFormOpen
    {
        get => _is_lend_form_open;
        set => SetProperty(ref _is_lend_form_open, value);
    }

    public bool IsNewContactOpen
    {
        get => _is_new_contact_open;
        set => SetProperty(ref _is_new_contact_open, value);
    }

    /// <summary>Confirmación de devolución abierta para <see cref="SelectedLoan"/>.</summary>
    public bool IsReturnOpen
    {
        get => _is_return_open;
        set => SetProperty(ref _is_return_open, value);
    }

    /// <summary>Préstamos sin devolver dentro de plazo.</summary>
    public int OpenCount
    {
        get => _open_count;
        private set => SetProperty(ref _open_count, value);
    }

    /// <summary>Préstamos sin devolver con la fecha ya pasada.</summary>
    public int OverdueCount
    {
        get => _overdue_count;
        private set
        {
            if (SetProperty(ref _overdue_count, value))
            {
                OnPropertyChanged(nameof(HasOverdue));
            }
        }
    }

    public int ReturnedCount
    {
        get => _returned_count;
        private set => SetProperty(ref _returned_count, value);
    }

    public int AllCount => _all_loans.Count;

    /// <summary>Hay préstamos devueltos que se pueden borrar.</summary>
    public bool HasReturned => ReturnedCount > 0;

    /// <summary>Con el filtro «Devueltos» y algo para borrar se muestra «Borrar devueltos».</summary>
    public bool CanDeleteAllReturned => IsReturnedFilter && HasReturned;

    public bool HasOverdue => OverdueCount > 0;

    public bool IsAllFilter
    {
        get => SelectedFilter?.Status is null;
        set => SelectFilter(value, null);
    }

    public bool IsOpenFilter
    {
        get => SelectedFilter?.Status == LoanStatus.Open;
        set => SelectFilter(value, LoanStatus.Open);
    }

    public bool IsOverdueFilter
    {
        get => SelectedFilter?.Status == LoanStatus.Overdue;
        set => SelectFilter(value, LoanStatus.Overdue);
    }

    public bool IsReturnedFilter
    {
        get => SelectedFilter?.Status == LoanStatus.Returned;
        set => SelectFilter(value, LoanStatus.Returned);
    }

    /// <summary>Cuánto queda del lote elegido, para no prestar de más.</summary>
    public string SelectedLotAvailableLabel => SelectedLot is { } lot
        ? $"Disponible: {DisplayText.ForQuantity(lot.Quantity)} {DisplayText.ForUnit(lot.Unit)}"
        : string.Empty;

    public bool HasChanges
    {
        get => _has_changes;
        private set => SetProperty(ref _has_changes, value);
    }

    public bool IsBusy
    {
        get => _is_busy;
        private set
        {
            if (SetProperty(ref _is_busy, value))
            {
                RefreshCommandStates();
            }
        }
    }

    public string StatusMessage
    {
        get => _status_message;
        private set => SetProperty(ref _status_message, value);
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

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public bool IsLoansEmpty => Loans.Count == 0;

    public string CountLabel => Loans.Count == 1 ? "1 préstamo" : $"{Loans.Count} préstamos";

    public LoanFilterOption? SelectedFilter
    {
        get => _selected_filter;
        set
        {
            if (SetProperty(ref _selected_filter, value))
            {
                ApplyLoanFilter(SelectedLoan?.Id);
                OnPropertyChanged(nameof(IsAllFilter));
                OnPropertyChanged(nameof(IsOpenFilter));
                OnPropertyChanged(nameof(IsOverdueFilter));
                OnPropertyChanged(nameof(IsReturnedFilter));
                OnPropertyChanged(nameof(CanDeleteAllReturned));
            }
        }
    }

    public LoanRowViewModel? SelectedLoan
    {
        get => _selected_loan;
        set
        {
            if (SetProperty(ref _selected_loan, value))
            {
                RefreshCommandStates();
            }
        }
    }

    public LendableLotOption? SelectedLot
    {
        get => _selected_lot;
        set
        {
            if (SetProperty(ref _selected_lot, value))
            {
                OnPropertyChanged(nameof(SelectedLotAvailableLabel));
                RefreshCommandStates();
            }
        }
    }

    public ContactDto? SelectedContact
    {
        get => _selected_contact;
        set
        {
            if (SetProperty(ref _selected_contact, value))
            {
                RefreshCommandStates();
            }
        }
    }

    public SpaceOption? SelectedDestinationSpace
    {
        get => _selected_destination_space;
        set
        {
            if (SetProperty(ref _selected_destination_space, value))
            {
                RefreshCommandStates();
            }
        }
    }

    public string QuantityText
    {
        get => _quantity_text;
        set => SetProperty(ref _quantity_text, value);
    }

    public DateTime? ExpectedReturnDate
    {
        get => _expected_return_date;
        set => SetProperty(ref _expected_return_date, value);
    }

    public string NotesText
    {
        get => _notes_text;
        set => SetProperty(ref _notes_text, value);
    }

    public string ContactNameText
    {
        get => _contact_name_text;
        set
        {
            if (SetProperty(ref _contact_name_text, value))
            {
                RefreshCommandStates();
            }
        }
    }

    public string ContactPhoneText
    {
        get => _contact_phone_text;
        set => SetProperty(ref _contact_phone_text, value);
    }

    public Task InitializeAsync() => RefreshAsync();

    public async Task RefreshAsync()
    {
        IsBusy = true;
        try
        {
            var loans_result = await _inventory_service.GetLoansAsync();
            if (loans_result.IsFailure)
            {
                SetError(loans_result.Error!.Message);
                return;
            }

            var contacts_result = await _inventory_service.GetContactsAsync();
            if (contacts_result.IsFailure)
            {
                SetError(contacts_result.Error!.Message);
                return;
            }

            var lots_result = await _inventory_service.GetLendableLotsAsync();
            if (lots_result.IsFailure)
            {
                SetError(lots_result.Error!.Message);
                return;
            }

            var tree_result = await _inventory_service.GetSpaceTreeAsync();
            if (tree_result.IsFailure)
            {
                SetError(tree_result.Error!.Message);
                return;
            }

            var selected_loan_id = SelectedLoan?.Id;
            var selected_lot_id = SelectedLot?.LotId;
            var selected_contact_id = SelectedContact?.Id;
            var selected_space_id = SelectedDestinationSpace?.Id;

            _all_loans = loans_result.Value!;
            ReplaceCollections(
                contacts_result.Value!,
                lots_result.Value!,
                tree_result.Value!,
                selected_lot_id,
                selected_contact_id,
                selected_space_id);
            ApplyLoanFilter(selected_loan_id);

            ErrorMessage = string.Empty;
            StatusMessage = IsLoansEmpty
                ? "Todavía no hay préstamos registrados."
                : $"{CountLabel} en la lista.";
        }
        catch (Exception exception)
        {
            SetError($"No se pudieron cargar los préstamos: {exception.Message}");
        }
        finally
        {
            IsBusy = false;
            RefreshCommandStates();
        }
    }

    public async Task LendAsync()
    {
        ErrorMessage = string.Empty;

        if (SelectedLot is null)
        {
            SetError("Selecciona el artículo que vas a prestar.");
            return;
        }

        if (SelectedContact is null)
        {
            SetError("Selecciona o crea un contacto.");
            return;
        }

        if (!TryParseQuantity(QuantityText, out var quantity) || quantity <= 0)
        {
            SetError("La cantidad debe ser mayor que cero.");
            return;
        }

        if (quantity > SelectedLot.Quantity)
        {
            SetError("El lote seleccionado no tiene suficiente stock.");
            return;
        }

        if (ExpectedReturnDate is not DateTime expected_return_date)
        {
            SetError("Indica la fecha prevista de devolución.");
            return;
        }

        IsBusy = true;
        var item_name = SelectedLot.ItemName;
        var contact_name = SelectedContact.Name;
        DateOnly expected_date;
        try
        {
            var result = await _inventory_service.LendItemAsync(new LendItemCommand(
                SelectedLot.LotId,
                SelectedContact.Id,
                quantity,
                DateOnly.FromDateTime(expected_return_date),
                NullIfWhiteSpace(NotesText)));

            if (result.IsFailure)
            {
                SetError(result.Error!.Message);
                return;
            }

            expected_date = DateOnly.FromDateTime(expected_return_date);
            HasChanges = true;
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync();
        StatusMessage = $"{item_name} prestado a {contact_name} " +
            $"hasta el {expected_date:dd/MM/yyyy}.";
        IsLendFormOpen = false;
        QuantityText = "1";
        NotesText = string.Empty;
    }

    public async Task ReturnSelectedAsync()
    {
        ErrorMessage = string.Empty;

        if (SelectedLoan is not { CanReturn: true } loan)
        {
            SetError("Selecciona un préstamo pendiente de devolución.");
            return;
        }

        if (SelectedDestinationSpace is null)
        {
            SetError("Elige el espacio donde guardar la devolución.");
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _inventory_service.ReturnLoanAsync(
                new ReturnLoanCommand(loan.Id, SelectedDestinationSpace.Id));

            if (result.IsFailure)
            {
                SetError(result.Error!.Message);
                return;
            }

            HasChanges = true;
        }
        finally
        {
            IsBusy = false;
        }

        var destination_name = SelectedDestinationSpace?.DisplayName ?? "el espacio elegido";
        await RefreshAsync();
        StatusMessage = $"Devuelto: {loan.ItemName} ({loan.ContactName}) en {destination_name}.";
        IsReturnOpen = false;
    }

    public async Task DeleteLoanAsync(LoanRowViewModel loan)
    {
        ErrorMessage = string.Empty;
        if (loan is not { IsReturned: true })
        {
            SetError("Solo se pueden borrar préstamos devueltos.");
            return;
        }

        if (!_confirm(
            "Borrar préstamo",
            $"¿Borrar el préstamo de «{loan.ItemName}» a {loan.ContactName}? Ya fue devuelto; el stock no cambia."))
        {
            return;
        }

        if (await DeleteLoansAsync([loan.Id]))
        {
            StatusMessage = $"Préstamo borrado: {loan.ItemName} ({loan.ContactName}).";
        }
    }

    public async Task DeleteAllReturnedAsync()
    {
        ErrorMessage = string.Empty;
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var returned_ids = _all_loans
            .Where(loan => ResolveStatus(loan, today) == LoanStatus.Returned)
            .Select(loan => loan.Id)
            .ToList();
        if (returned_ids.Count == 0)
        {
            return;
        }

        var label = returned_ids.Count == 1 ? "el préstamo devuelto" : $"los {returned_ids.Count} préstamos devueltos";
        if (!_confirm("Borrar devueltos", $"¿Borrar {label}? Los préstamos vigentes no se tocan y el stock no cambia."))
        {
            return;
        }

        if (await DeleteLoansAsync(returned_ids))
        {
            StatusMessage = returned_ids.Count == 1
                ? "Se borró 1 préstamo devuelto."
                : $"Se borraron {returned_ids.Count} préstamos devueltos.";
        }
    }

    private async Task<bool> DeleteLoansAsync(IReadOnlyList<Guid> loan_ids)
    {
        var deleted_count = 0;
        var error_message = string.Empty;
        IsBusy = true;
        try
        {
            foreach (var loan_id in loan_ids)
            {
                var result = await _inventory_service.DeleteLoanAsync(new DeleteLoanCommand(loan_id));
                if (result.IsFailure)
                {
                    error_message = result.Error!.Message;
                    break;
                }

                deleted_count++;
                HasChanges = true;
            }
        }
        finally
        {
            IsBusy = false;
        }

        if (deleted_count > 0)
        {
            await RefreshAsync();
        }

        if (error_message.Length > 0)
        {
            SetError(error_message);
            return false;
        }

        return true;
    }

    public async Task CreateContactAsync()
    {
        ErrorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(ContactNameText))
        {
            SetError("Escribe el nombre del contacto.");
            return;
        }

        IsBusy = true;
        ContactDto? created_contact = null;
        try
        {
            var result = await _inventory_service.CreateContactAsync(new CreateContactCommand(
                ContactNameText,
                NullIfWhiteSpace(ContactPhoneText)));

            if (result.IsFailure)
            {
                SetError(result.Error!.Message);
                return;
            }

            created_contact = result.Value;
            HasChanges = true;
            IsNewContactOpen = false;
            ContactNameText = string.Empty;
            ContactPhoneText = string.Empty;
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync();
        SelectedContact = created_contact is null
            ? SelectedContact
            : Contacts.FirstOrDefault(contact => contact.Id == created_contact.Id);
        StatusMessage = created_contact is null
            ? StatusMessage
            : $"Contacto creado: {created_contact.Name}.";
    }

    private async Task BeginReturnAsync(LoanRowViewModel? loan)
    {
        if (loan is not { CanReturn: true })
        {
            return;
        }

        SelectedLoan = loan;
        IsReturnOpen = true;

        // Se propone el espacio de donde salió. Si se prestó el lote entero ya no
        // figura entre los prestables, así que se busca en el detalle del artículo.
        var origin_space_id = LendableLots.FirstOrDefault(lot => lot.LotId == loan.LotId)?.SpaceId;
        if (origin_space_id is null)
        {
            var detail = await _inventory_service.GetItemDetailAsync(loan.ItemId);
            origin_space_id = detail.IsSuccess
                ? detail.Value!.StockLots.FirstOrDefault(lot => lot.Id == loan.LotId)?.SpaceId
                : null;
        }

        if (DestinationSpaces.FirstOrDefault(space => space.Id == origin_space_id) is { } origin_space)
        {
            SelectedDestinationSpace = origin_space;
        }
    }

    private void SetReturnInDays(string? days_text)
    {
        if (int.TryParse(days_text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days))
        {
            ExpectedReturnDate = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime)
                .AddDays(days)
                .ToDateTime(TimeOnly.MinValue);
        }
    }

    private void SelectFilter(bool is_checked, LoanStatus? status)
    {
        if (is_checked)
        {
            SelectedFilter = Filters.First(filter => filter.Status == status);
        }
    }

    private void ReplaceCollections(
        IReadOnlyList<ContactDto> contacts,
        IReadOnlyList<LendableLotDto> lots,
        IReadOnlyList<SpaceTreeItemDto> tree,
        Guid? selected_lot_id,
        Guid? selected_contact_id,
        Guid? selected_space_id)
    {
        Contacts.Clear();
        foreach (var contact in contacts)
        {
            Contacts.Add(contact);
        }

        LendableLots.Clear();
        foreach (var lot in lots)
        {
            LendableLots.Add(new LendableLotOption(
                lot.LotId,
                lot.ItemId,
                lot.ItemName,
                lot.Unit,
                lot.SpaceId,
                lot.LocationPath,
                lot.Quantity,
                lot.ExpiryDate));
        }

        DestinationSpaces.Clear();
        foreach (var option in SpaceOptionsBuilder.Build(tree).Where(option => option.CanStoreItems))
        {
            DestinationSpaces.Add(option);
        }

        SelectedContact = contacts.FirstOrDefault(contact => contact.Id == selected_contact_id)
            ?? contacts.FirstOrDefault();
        SelectedLot = LendableLots.FirstOrDefault(lot => lot.LotId == selected_lot_id)
            ?? LendableLots.FirstOrDefault();
        SelectedDestinationSpace = DestinationSpaces.FirstOrDefault(space => space.Id == selected_space_id)
            ?? DestinationSpaces.FirstOrDefault();
    }

    private void ApplyLoanFilter(Guid? selected_loan_id)
    {
        var filter_status = SelectedFilter?.Status;
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var filtered_loans = _all_loans
            .Where(loan => filter_status is null || ResolveStatus(loan, today) == filter_status)
            // Primero lo que hay que reclamar: vencidos, luego vigentes por fecha
            // de devolución y al final los devueltos, del más reciente al más viejo.
            .OrderBy(loan => ResolveStatus(loan, today) switch
            {
                LoanStatus.Overdue => 0,
                LoanStatus.Open => 1,
                _ => 2
            })
            .ThenBy(loan => ResolveStatus(loan, today) == LoanStatus.Returned ? DateOnly.MaxValue : loan.ExpectedReturnDate)
            .ThenByDescending(loan => loan.ReturnedAtUtc ?? loan.LoanedAtUtc)
            .ToList();

        Loans.Clear();
        foreach (var loan in filtered_loans)
        {
            Loans.Add(new LoanRowViewModel(loan, today));
        }

        SelectedLoan = Loans.FirstOrDefault(loan => loan.Id == selected_loan_id)
            ?? Loans.FirstOrDefault();
        OnPropertyChanged(nameof(IsLoansEmpty));
        OnPropertyChanged(nameof(CountLabel));
        OpenCount = _all_loans.Count(loan => ResolveStatus(loan, today) == LoanStatus.Open);
        OverdueCount = _all_loans.Count(loan => ResolveStatus(loan, today) == LoanStatus.Overdue);
        ReturnedCount = _all_loans.Count(loan => ResolveStatus(loan, today) == LoanStatus.Returned);
        OnPropertyChanged(nameof(AllCount));
        OnPropertyChanged(nameof(HasReturned));
        OnPropertyChanged(nameof(CanDeleteAllReturned));
    }

    private static LoanStatus ResolveStatus(LoanDto loan, DateOnly today)
    {
        if (loan.Status == LoanStatus.Returned || loan.ReturnedAtUtc is not null)
        {
            return LoanStatus.Returned;
        }

        return loan.ExpectedReturnDate < today
            ? LoanStatus.Overdue
            : LoanStatus.Open;
    }

    private static bool TryParseQuantity(string text, out decimal quantity) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out quantity)
        || decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out quantity);

    private static string? NullIfWhiteSpace(string text) =>
        string.IsNullOrWhiteSpace(text) ? null : text;

    private void SetError(string message)
    {
        ErrorMessage = message;
        StatusMessage = "Revisa los datos e inténtalo de nuevo.";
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
        SetError($"Ocurrió un error inesperado: {exception.Message}");
    }
}

public sealed record LoanFilterOption(string Label, LoanStatus? Status);

public sealed record LendableLotOption(
    Guid LotId,
    Guid ItemId,
    string ItemName,
    UnitOfMeasure Unit,
    Guid SpaceId,
    string LocationPath,
    decimal Quantity,
    DateOnly? ExpiryDate)
{
    public string DisplayName
    {
        get
        {
            var location = string.IsNullOrWhiteSpace(LocationPath)
                ? string.Empty
                : $" — {LocationPath}";
            var expiry = ExpiryDate is DateOnly date
                ? $", vence {date:dd/MM/yyyy}"
                : string.Empty;

            return $"{ItemName}{location} " +
                $"({DisplayText.ForQuantity(Quantity)} {DisplayText.ForUnit(Unit)}{expiry})";
        }
    }
}

/// <summary>Fila de la lista con las etiquetas ya formateadas para WPF.</summary>
public sealed class LoanRowViewModel
{
    private readonly LoanDto _loan;
    private readonly DateOnly _today;

    public LoanRowViewModel(LoanDto loan, DateOnly today)
    {
        _loan = loan ?? throw new ArgumentNullException(nameof(loan));
        _today = today;
        Status = loan.Status == LoanStatus.Returned || loan.ReturnedAtUtc is not null
            ? LoanStatus.Returned
            : loan.ExpectedReturnDate < today
                ? LoanStatus.Overdue
                : LoanStatus.Open;
    }

    public Guid Id => _loan.Id;

    public Guid LotId => _loan.LotId;

    public Guid ItemId => _loan.ItemId;

    public LoanStatus Status { get; }

    public string ItemName => _loan.ItemName;

    public string ContactName => _loan.ContactName;

    public string QuantityLabel => DisplayText.ForQuantity(_loan.Quantity);

    public string ContactLabel => $"Prestado a {_loan.ContactName}";

    public string LoanLabel => $"Prestado el {_loan.LoanedAtUtc.ToLocalTime():dd/MM/yyyy}";

    public string ScheduleLabel => CanReturn
        ? $"Devolver antes del {_loan.ExpectedReturnDate:dd/MM/yyyy}"
        : _loan.ReturnedAtUtc is DateTimeOffset returned_at
            ? $"Devuelto el {returned_at.ToLocalTime():dd/MM/yyyy}"
            : "Devuelto";

    public string StatusLabel => Status switch
    {
        LoanStatus.Overdue => "Vencido",
        LoanStatus.Returned => "Devuelto",
        _ => "Vigente"
    };

    public bool IsOverdue => Status == LoanStatus.Overdue;

    public bool CanReturn => Status != LoanStatus.Returned;

    public bool IsReturned => Status == LoanStatus.Returned;

    /// <summary>Plazo en palabras: «Vence en 3 días», «Vencido hace 2 días»…</summary>
    public string DueLabel
    {
        get
        {
            if (IsReturned)
            {
                return _loan.ReturnedAtUtc is DateTimeOffset returned_at
                    ? $"Devuelto el {returned_at.ToLocalTime():dd/MM/yyyy}"
                    : "Devuelto";
            }

            var days = _loan.ExpectedReturnDate.DayNumber - _today.DayNumber;
            return days switch
            {
                < -1 => $"Vencido hace {-days} días",
                -1 => "Venció ayer",
                0 => "Vence hoy",
                1 => "Vence mañana",
                _ => $"Vence en {days} días"
            };
        }
    }

    /// <summary>Vence hoy o mañana: se resalta como aviso.</summary>
    public bool IsDueSoon => !IsReturned
        && !IsOverdue
        && _loan.ExpectedReturnDate.DayNumber - _today.DayNumber <= 1;

    public string? Notes => _loan.Notes;

    public string NotesLabel => _loan.Notes ?? string.Empty;

    public bool HasNotes => !string.IsNullOrWhiteSpace(_loan.Notes);
}
