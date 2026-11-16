namespace HomeInventory.Desktop.Presentation;

/// <summary>Diseño de un espacio en centímetros del plano.</summary>
public sealed record PlanLayoutSnapshot(
    Guid SpaceId,
    decimal PositionX,
    decimal PositionZ,
    decimal Width,
    decimal Depth,
    decimal RotationYDegrees);

/// <summary>Cambio de diseño que se puede deshacer y rehacer.</summary>
public sealed class PlanLayoutCommand
{
    private readonly Func<PlanLayoutSnapshot, Task<bool>> _apply_layout;

    public PlanLayoutCommand(
        PlanLayoutSnapshot before,
        PlanLayoutSnapshot after,
        Func<PlanLayoutSnapshot, Task<bool>> apply_layout)
    {
        Before = before ?? throw new ArgumentNullException(nameof(before));
        After = after ?? throw new ArgumentNullException(nameof(after));
        _apply_layout = apply_layout ?? throw new ArgumentNullException(nameof(apply_layout));
    }

    public PlanLayoutSnapshot Before { get; }

    public PlanLayoutSnapshot After { get; }

    public Task<bool> UndoAsync() => _apply_layout(Before);

    public Task<bool> RedoAsync() => _apply_layout(After);
}

/// <summary>
/// Pila de deshacer y rehacer para los cambios de diseño del plano. Guarda
/// como máximo <see cref="maximum_entries"/> cambios y descarta los más
/// antiguos.
/// </summary>
public sealed class PlanLayoutHistory
{
    public const int maximum_entries = 50;

    private readonly List<PlanLayoutCommand> _undo = [];
    private readonly List<PlanLayoutCommand> _redo = [];

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public void Record(PlanLayoutCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _undo.Add(command);
        if (_undo.Count > maximum_entries)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
    }

    public async Task<bool> UndoAsync()
    {
        var command = TakeLast(_undo);
        if (command is null)
        {
            return false;
        }

        if (!await command.UndoAsync())
        {
            _undo.Add(command);
            return false;
        }

        _redo.Add(command);
        return true;
    }

    public async Task<bool> RedoAsync()
    {
        var command = TakeLast(_redo);
        if (command is null)
        {
            return false;
        }

        if (!await command.RedoAsync())
        {
            _redo.Add(command);
            return false;
        }

        _undo.Add(command);
        return true;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    private static PlanLayoutCommand? TakeLast(List<PlanLayoutCommand> commands)
    {
        if (commands.Count == 0)
        {
            return null;
        }

        var command = commands[^1];
        commands.RemoveAt(commands.Count - 1);
        return command;
    }
}
