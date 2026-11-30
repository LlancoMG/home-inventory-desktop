namespace HomeInventory.Desktop.Presentation;

/// <summary>Diseño de un espacio en centímetros del plano.</summary>
public sealed record PlanLayoutSnapshot(
    Guid SpaceId,
    decimal PositionX,
    decimal PositionZ,
    decimal Width,
    decimal Depth,
    decimal RotationYDegrees,
    Guid? ParentId = null);

/// <summary>Par de diseños antes y después de un cambio.</summary>
public sealed record PlanLayoutChange(PlanLayoutSnapshot Before, PlanLayoutSnapshot After);

/// <summary>Cambio del plano que se puede deshacer y rehacer.</summary>
public interface IPlanHistoryCommand
{
    Task<bool> UndoAsync();

    Task<bool> RedoAsync();
}

/// <summary>Cambio de diseño que se puede deshacer y rehacer.</summary>
public sealed class PlanLayoutCommand : IPlanHistoryCommand
{
    private readonly Func<PlanLayoutSnapshot, Task<bool>> _apply_layout;
    private readonly IReadOnlyList<PlanLayoutChange> _changes;

    public PlanLayoutCommand(
        PlanLayoutSnapshot before,
        PlanLayoutSnapshot after,
        Func<PlanLayoutSnapshot, Task<bool>> apply_layout)
        : this(
            [new PlanLayoutChange(
                before ?? throw new ArgumentNullException(nameof(before)),
                after ?? throw new ArgumentNullException(nameof(after)))],
            apply_layout)
    {
    }

    public PlanLayoutCommand(
        IReadOnlyList<PlanLayoutChange> changes,
        Func<PlanLayoutSnapshot, Task<bool>> apply_layout)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count == 0)
        {
            throw new ArgumentException("El cambio debe incluir al menos un diseño.", nameof(changes));
        }

        _changes = changes;
        _apply_layout = apply_layout ?? throw new ArgumentNullException(nameof(apply_layout));
    }

    /// <summary>Todos los diseños que se aplican juntos, en orden.</summary>
    public IReadOnlyList<PlanLayoutChange> Changes => _changes;

    public PlanLayoutSnapshot Before => _changes[0].Before;

    public PlanLayoutSnapshot After => _changes[0].After;

    public Task<bool> UndoAsync() => ApplyAsync(before: true);

    public Task<bool> RedoAsync() => ApplyAsync(before: false);

    private async Task<bool> ApplyAsync(bool before)
    {
        foreach (var change in _changes)
        {
            if (!await _apply_layout(before ? change.Before : change.After))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// Pila de deshacer y rehacer para los cambios del plano. Guarda como máximo
/// <see cref="maximum_entries"/> cambios y descarta los más antiguos.
/// </summary>
public sealed class PlanLayoutHistory
{
    public const int maximum_entries = 50;

    private readonly List<IPlanHistoryCommand> _undo = [];
    private readonly List<IPlanHistoryCommand> _redo = [];

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public void Record(IPlanHistoryCommand command)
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

    private static IPlanHistoryCommand? TakeLast(List<IPlanHistoryCommand> commands)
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
