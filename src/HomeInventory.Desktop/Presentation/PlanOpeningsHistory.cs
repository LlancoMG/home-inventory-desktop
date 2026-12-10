using HomeInventory.Application.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>Paredes y puertas de un espacio antes o después de un cambio.</summary>
public sealed record PlanOpeningsSnapshot(
    Guid SpaceId,
    IReadOnlyList<SpaceWallInput> Walls);

/// <summary>
/// Cambio de paredes y puertas que se puede deshacer y rehacer. Guarda el
/// conjunto completo del espacio para que al volver atrás no queden puertas ni
/// paredes sueltas.
/// </summary>
public sealed class PlanOpeningsCommand : IPlanHistoryCommand
{
    private readonly Func<PlanOpeningsSnapshot, Task<bool>> _apply;

    public PlanOpeningsCommand(
        PlanOpeningsSnapshot before,
        PlanOpeningsSnapshot after,
        Func<PlanOpeningsSnapshot, Task<bool>> apply,
        string description = PlanHistoryText.default_description)
    {
        Before = before ?? throw new ArgumentNullException(nameof(before));
        After = after ?? throw new ArgumentNullException(nameof(after));
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        Description = PlanHistoryText.Normalize(description);
    }

    public string Description { get; }

    public PlanOpeningsSnapshot Before { get; }

    public PlanOpeningsSnapshot After { get; }

    public Task<bool> UndoAsync() => _apply(Before);

    public Task<bool> RedoAsync() => _apply(After);
}
