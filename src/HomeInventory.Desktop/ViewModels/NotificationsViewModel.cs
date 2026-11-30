using System.Collections.ObjectModel;
using System.Globalization;
using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Stock;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Estado del centro de notificaciones: lista de avisos visibles, contador de
/// no leídos y acciones para leer, posponer y descartar.
/// </summary>
public sealed class NotificationsViewModel : ObservableObject
{
    private readonly IInventoryService _inventory_service;
    private readonly IClock _clock;
    private readonly List<RelayCommandBase> _commands = [];

    private NotificationRowViewModel? _selected_notification;
    private SnoozeOption? _selected_snooze_option;
    private bool _is_busy;
    private string _status_message = "Listo.";
    private string _error_message = string.Empty;
    private bool _has_changes;

    public NotificationsViewModel(
        IInventoryService inventory_service,
        IClock? clock = null)
    {
        _inventory_service = inventory_service ?? throw new ArgumentNullException(nameof(inventory_service));
        _clock = clock ?? new SystemClock();

        SnoozeOptions =
        [
            new SnoozeOption("1 día", 1),
            new SnoozeOption("3 días", 3),
            new SnoozeOption("1 semana", 7)
        ];
        _selected_snooze_option = SnoozeOptions[0];

        RefreshCommand = Register(new AsyncRelayCommand(RefreshAsync, () => !IsBusy, HandleCommandError));
        MarkReadCommand = Register(new AsyncRelayCommand(
            MarkReadAsync,
            () => !IsBusy && SelectedNotification is { IsRead: false },
            HandleCommandError));
        MarkAllReadCommand = Register(new AsyncRelayCommand(
            MarkAllReadAsync,
            () => !IsBusy && UnreadCount > 0,
            HandleCommandError));
        SnoozeCommand = Register(new AsyncRelayCommand(
            SnoozeAsync,
            () => !IsBusy && SelectedNotification is not null,
            HandleCommandError));
        DismissCommand = Register(new AsyncRelayCommand(
            DismissAsync,
            () => !IsBusy && SelectedNotification is not null,
            HandleCommandError));
    }

    public ObservableCollection<NotificationRowViewModel> Notifications { get; } = [];

    public IReadOnlyList<SnoozeOption> SnoozeOptions { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand MarkReadCommand { get; }

    public AsyncRelayCommand MarkAllReadCommand { get; }

    public AsyncRelayCommand SnoozeCommand { get; }

    public AsyncRelayCommand DismissCommand { get; }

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

    public bool IsEmpty => Notifications.Count == 0;

    public int UnreadCount => Notifications.Count(notification => notification.IsUnread);

    public bool HasUnread => UnreadCount > 0;

    public string CountLabel => Notifications.Count == 1
        ? "1 aviso"
        : $"{Notifications.Count} avisos";

    public string UnreadLabel => UnreadCount switch
    {
        0 => "Todo leído",
        1 => "1 sin leer",
        _ => $"{UnreadCount} sin leer"
    };

    public NotificationRowViewModel? SelectedNotification
    {
        get => _selected_notification;
        set
        {
            if (SetProperty(ref _selected_notification, value))
            {
                RefreshCommandStates();
            }
        }
    }

    public SnoozeOption? SelectedSnoozeOption
    {
        get => _selected_snooze_option;
        set => SetProperty(ref _selected_snooze_option, value);
    }

    public Task InitializeAsync() => RefreshAsync();

    public async Task RefreshAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _inventory_service.GetNotificationsAsync();
            if (result.IsFailure)
            {
                SetError(result.Error!.Message);
                return;
            }

            ReplaceNotifications(result.Value!);
            ErrorMessage = string.Empty;
            StatusMessage = IsEmpty
                ? "No hay notificaciones pendientes."
                : $"{CountLabel} · {UnreadLabel}.";
        }
        catch (Exception exception)
        {
            SetError($"No se pudieron cargar las notificaciones: {exception.Message}");
        }
        finally
        {
            IsBusy = false;
            RefreshCommandStates();
        }
    }

    public async Task MarkReadAsync()
    {
        ErrorMessage = string.Empty;

        if (SelectedNotification is not { IsRead: false } notification)
        {
            SetError("Selecciona una notificación sin leer.");
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _inventory_service.MarkNotificationAsReadAsync(notification.Id);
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

        await RefreshAsync();
        StatusMessage = $"Notificación leída: {notification.Title}.";
    }

    public async Task MarkAllReadAsync()
    {
        ErrorMessage = string.Empty;

        if (UnreadCount == 0)
        {
            SetError("No hay notificaciones sin leer.");
            return;
        }

        IsBusy = true;
        int marked_count;
        try
        {
            var result = await _inventory_service.MarkAllNotificationsAsReadAsync();
            if (result.IsFailure)
            {
                SetError(result.Error!.Message);
                return;
            }

            marked_count = result.Value;
            if (marked_count > 0)
            {
                HasChanges = true;
            }
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync();
        StatusMessage = marked_count == 1
            ? "1 notificación marcada como leída."
            : $"{marked_count} notificaciones marcadas como leídas.";
    }

    public async Task SnoozeAsync()
    {
        ErrorMessage = string.Empty;

        if (SelectedNotification is not NotificationRowViewModel notification)
        {
            SetError("Selecciona una notificación para posponerla.");
            return;
        }

        var option = SelectedSnoozeOption ?? SnoozeOptions[0];
        var snoozed_until = _clock.UtcNow.AddDays(option.Days);

        IsBusy = true;
        try
        {
            var result = await _inventory_service.SnoozeNotificationAsync(
                notification.Id,
                snoozed_until);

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

        await RefreshAsync();
        StatusMessage = $"Notificación pospuesta hasta el " +
            $"{snoozed_until.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.CurrentCulture)}.";
    }

    public async Task DismissAsync()
    {
        ErrorMessage = string.Empty;

        if (SelectedNotification is not NotificationRowViewModel notification)
        {
            SetError("Selecciona una notificación para descartarla.");
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _inventory_service.DismissNotificationAsync(notification.Id);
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

        await RefreshAsync();
        StatusMessage = $"Notificación descartada: {notification.Title}.";
    }

    private void ReplaceNotifications(IReadOnlyList<NotificationDto> notifications)
    {
        var selected_id = SelectedNotification?.Id;

        Notifications.Clear();
        foreach (var notification in notifications)
        {
            Notifications.Add(new NotificationRowViewModel(notification));
        }

        SelectedNotification = Notifications.FirstOrDefault(item => item.Id == selected_id)
            ?? Notifications.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(UnreadCount));
        OnPropertyChanged(nameof(HasUnread));
        OnPropertyChanged(nameof(CountLabel));
        OnPropertyChanged(nameof(UnreadLabel));
        RefreshCommandStates();
    }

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

public sealed record SnoozeOption(string Label, int Days);

/// <summary>Fila de la lista con las etiquetas ya formateadas para WPF.</summary>
public sealed class NotificationRowViewModel
{
    private readonly NotificationDto _notification;

    public NotificationRowViewModel(NotificationDto notification)
    {
        _notification = notification ?? throw new ArgumentNullException(nameof(notification));
    }

    public Guid Id => _notification.Id;

    public string Title => _notification.Title;

    public string Message => _notification.Message;

    public NotificationType Type => _notification.Type;

    public NotificationSeverity Severity => _notification.Severity;

    public bool IsRead => _notification.IsRead;

    public bool IsUnread => !IsRead;

    public bool IsCritical => Severity == NotificationSeverity.Critical;

    public bool IsWarning => Severity == NotificationSeverity.Warning;

    public string SeverityLabel => Severity switch
    {
        NotificationSeverity.Critical => "Crítica",
        NotificationSeverity.Warning => "Advertencia",
        _ => "Información"
    };

    public string TypeLabel => Type switch
    {
        NotificationType.ExpiryApproaching => "Vence pronto",
        NotificationType.Expired => "Vencido",
        NotificationType.LowStock => "Stock bajo",
        NotificationType.OutOfStock => "Sin stock",
        NotificationType.WarrantyExpiring => "Garantía",
        NotificationType.LoanOverdue => "Préstamo vencido",
        NotificationType.LoanDueSoon => "Devolución próxima",
        NotificationType.ChangedByOther => "Cambio de otro usuario",
        _ => Type.ToString()
    };

    /// <summary>Tipo de registro afectado, para saber de qué trata el aviso.</summary>
    public string EntityLabel => _notification.EntityType switch
    {
        nameof(StockLot) => "Lote de stock",
        nameof(Item) => "Artículo",
        nameof(Loan) => "Préstamo",
        var entity_type when string.IsNullOrWhiteSpace(entity_type) => "Registro",
        var entity_type => entity_type
    };

    public string CreatedLabel => _notification.CreatedAtUtc
        .ToLocalTime()
        .ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture);

    public string StatusLabel => IsRead ? "Leída" : "Sin leer";
}
