namespace HomeInventory.Desktop.Presentation;

/// <summary>Transformación 3D que se puede deshacer y rehacer.</summary>
public sealed class Scene3DSpaceHistoryCommand : IPlanHistoryCommand
{
    private readonly Func<Scene3DSpaceTransform, Task<bool>> _apply_transform;

    public Scene3DSpaceHistoryCommand(
        Scene3DSpaceTransform before,
        Scene3DSpaceTransform after,
        Func<Scene3DSpaceTransform, Task<bool>> apply_transform,
        string description = PlanHistoryText.default_description)
    {
        Before = before ?? throw new ArgumentNullException(nameof(before));
        After = after ?? throw new ArgumentNullException(nameof(after));
        _apply_transform = apply_transform ?? throw new ArgumentNullException(nameof(apply_transform));
        Description = PlanHistoryText.Normalize(description);
    }

    public string Description { get; }

    public Scene3DSpaceTransform Before { get; }

    public Scene3DSpaceTransform After { get; }

    public Task<bool> UndoAsync() => _apply_transform(Before);

    public Task<bool> RedoAsync() => _apply_transform(After);
}
