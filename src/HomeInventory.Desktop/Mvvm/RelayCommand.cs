using System.Windows.Input;

namespace HomeInventory.Desktop.Mvvm;

public abstract class RelayCommandBase : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public abstract bool CanExecute(object? parameter);

    public abstract void Execute(object? parameter);

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class RelayCommand : RelayCommandBase
{
    private readonly Action _execute;
    private readonly Func<bool>? _can_execute;

    public RelayCommand(Action execute, Func<bool>? can_execute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _can_execute = can_execute;
    }

    public override bool CanExecute(object? parameter) => _can_execute?.Invoke() ?? true;

    public override void Execute(object? parameter) => _execute();
}

public sealed class RelayCommand<T> : RelayCommandBase
{
    private readonly Action<T> _execute;
    private readonly Func<T, bool>? _can_execute;

    public RelayCommand(Action<T> execute, Func<T, bool>? can_execute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _can_execute = can_execute;
    }

    public override bool CanExecute(object? parameter) =>
        parameter is T typed_value && (_can_execute?.Invoke(typed_value) ?? true);

    public override void Execute(object? parameter)
    {
        if (parameter is T typed_value)
        {
            _execute(typed_value);
        }
    }
}

public sealed class AsyncRelayCommand<T> : RelayCommandBase
{
    private readonly Func<T, Task> _execute;
    private readonly Func<T, bool>? _can_execute;
    private readonly Action<Exception>? _on_error;
    private bool _is_executing;

    public AsyncRelayCommand(
        Func<T, Task> execute,
        Func<T, bool>? can_execute = null,
        Action<Exception>? on_error = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _can_execute = can_execute;
        _on_error = on_error;
    }

    public Task? ExecutionTask { get; private set; }

    public override bool CanExecute(object? parameter) =>
        !_is_executing
        && parameter is T typed_value
        && (_can_execute?.Invoke(typed_value) ?? true);

    public override async void Execute(object? parameter) => await ExecuteAsync(parameter);

    public async Task ExecuteAsync(object? parameter)
    {
        if (!CanExecute(parameter) || parameter is not T typed_value)
        {
            return;
        }

        _is_executing = true;
        RaiseCanExecuteChanged();
        ExecutionTask = ExecuteCoreAsync(typed_value);
        await ExecutionTask;
    }

    private async Task ExecuteCoreAsync(T value)
    {
        try
        {
            await _execute(value);
        }
        catch (Exception exception)
        {
            _on_error?.Invoke(exception);
        }
        finally
        {
            _is_executing = false;
            RaiseCanExecuteChanged();
        }
    }
}

/// <summary>
/// Comando asíncrono que evita ejecuciones simultáneas y expone la tarea
/// para poder probarlo de forma determinista.
/// </summary>
public sealed class AsyncRelayCommand : RelayCommandBase
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _can_execute;
    private readonly Action<Exception>? _on_error;
    private readonly bool _allow_concurrent_executions;
    private bool _is_executing;

    /// <param name="allow_concurrent_executions">
    /// Permite volver a ejecutarlo mientras la ejecución anterior sigue abierta.
    /// Lo usan los paneles desplegables: el segundo clic en su botón los cierra.
    /// </param>
    public AsyncRelayCommand(
        Func<Task> execute,
        Func<bool>? can_execute = null,
        Action<Exception>? on_error = null,
        bool allow_concurrent_executions = false)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _can_execute = can_execute;
        _on_error = on_error;
        _allow_concurrent_executions = allow_concurrent_executions;
    }

    public Task? ExecutionTask { get; private set; }

    public override bool CanExecute(object? parameter) =>
        (_allow_concurrent_executions || !_is_executing) && (_can_execute?.Invoke() ?? true);

    public override async void Execute(object? parameter) => await ExecuteAsync();

    public async Task ExecuteAsync()
    {
        if (!CanExecute(null))
        {
            return;
        }

        _is_executing = true;
        RaiseCanExecuteChanged();

        ExecutionTask = ExecuteCoreAsync();
        await ExecutionTask;
    }

    private async Task ExecuteCoreAsync()
    {
        try
        {
            await _execute();
        }
        catch (Exception exception)
        {
            _on_error?.Invoke(exception);
        }
        finally
        {
            _is_executing = false;
            RaiseCanExecuteChanged();
        }
    }
}
