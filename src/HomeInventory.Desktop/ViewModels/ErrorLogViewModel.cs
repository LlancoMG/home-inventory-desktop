using System.Collections.ObjectModel;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Pantalla «Registro de errores» (T-12.02): muestra las últimas entradas del
/// registro local, por defecto solo errores, con su detalle técnico. Copiar y
/// abrir la carpeta se delegan para no usar tipos de interfaz aquí.
/// </summary>
public sealed class ErrorLogViewModel : ObservableObject
{
    private readonly string? _logs_directory;
    private readonly Func<string, IReadOnlyList<ErrorLogEntry>> _read_entries;
    private readonly Action<string> _copy_text;
    private readonly Action<string> _open_folder;
    private IReadOnlyList<ErrorLogEntry> _all_entries = [];
    private bool _show_only_errors = true;
    private ErrorLogEntry? _selected_entry;
    private string _status_message = string.Empty;

    public ErrorLogViewModel(
        string? logs_directory,
        Func<string, IReadOnlyList<ErrorLogEntry>> read_entries,
        Action<string> copy_text,
        Action<string> open_folder)
    {
        _logs_directory = logs_directory;
        _read_entries = read_entries ?? throw new ArgumentNullException(nameof(read_entries));
        _copy_text = copy_text ?? throw new ArgumentNullException(nameof(copy_text));
        _open_folder = open_folder ?? throw new ArgumentNullException(nameof(open_folder));
        RefreshCommand = new RelayCommand(Refresh);
        CopyCommand = new RelayCommand(Copy, () => SelectedEntry is not null);
        OpenFolderCommand = new RelayCommand(OpenFolder, () => HasLogsDirectory);
    }

    public ObservableCollection<ErrorLogEntry> Entries { get; } = [];

    public RelayCommand RefreshCommand { get; }

    public RelayCommand CopyCommand { get; }

    public RelayCommand OpenFolderCommand { get; }

    public bool HasLogsDirectory => !string.IsNullOrWhiteSpace(_logs_directory);

    public string LogsDirectoryLabel => HasLogsDirectory
        ? $"Los registros se guardan en {_logs_directory} y se borran a los {AppLog.retained_days} días."
        : "El registro no está activo en esta sesión.";

    public bool ShowOnlyErrors
    {
        get => _show_only_errors;
        set
        {
            if (SetProperty(ref _show_only_errors, value))
            {
                ApplyFilter();
            }
        }
    }

    public ErrorLogEntry? SelectedEntry
    {
        get => _selected_entry;
        set
        {
            if (SetProperty(ref _selected_entry, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                CopyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasSelection => SelectedEntry is not null;

    public bool IsEmpty => Entries.Count == 0;

    public string EmptyText => ShowOnlyErrors
        ? "No hay errores registrados. ¡Todo en orden!"
        : "El registro está vacío.";

    public string CountLabel => Entries.Count == 1 ? "1 entrada" : $"{Entries.Count} entradas";

    public string StatusMessage
    {
        get => _status_message;
        private set => SetProperty(ref _status_message, value);
    }

    public void Refresh()
    {
        _all_entries = HasLogsDirectory ? _read_entries(_logs_directory!) : [];
        ApplyFilter();
        StatusMessage = string.Empty;
    }

    private void ApplyFilter()
    {
        var selected_entry = SelectedEntry;
        Entries.Clear();
        foreach (var entry in _all_entries.Where(entry => !ShowOnlyErrors || entry.IsError))
        {
            Entries.Add(entry);
        }

        SelectedEntry = selected_entry is not null && Entries.Contains(selected_entry)
            ? selected_entry
            : Entries.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(CountLabel));
    }

    private void Copy()
    {
        if (SelectedEntry is not { } entry)
        {
            return;
        }

        _copy_text(entry.FullText);
        StatusMessage = "Detalle copiado al portapapeles.";
    }

    private void OpenFolder()
    {
        if (HasLogsDirectory)
        {
            _open_folder(_logs_directory!);
        }
    }
}
