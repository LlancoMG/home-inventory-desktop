using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanLayoutHistoryTests
{
    [Fact]
    public async Task Record_EnablesUndoAndClearsRedo()
    {
        var history = new PlanLayoutHistory();
        var applied = new List<decimal>();
        var command = CreateCommand(10, 20, applied);

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);

        history.Record(command);

        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);

        Assert.True(await history.UndoAsync());
        Assert.Equal(10m, Assert.Single(applied));
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);

        history.Record(CreateCommand(30, 40, applied));

        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public async Task UndoAndRedo_ApplyTheBeforeAndAfterLayouts()
    {
        var history = new PlanLayoutHistory();
        var applied = new List<decimal>();
        history.Record(CreateCommand(10, 20, applied));

        Assert.True(await history.UndoAsync());
        Assert.True(await history.RedoAsync());

        Assert.Equal(2, applied.Count);
        Assert.Equal(10m, applied[0]);
        Assert.Equal(20m, applied[1]);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void PlanLayoutCommand_RejectsEmptyChanges()
    {
        Assert.Throws<ArgumentException>(() => new PlanLayoutCommand(
            [],
            _ => Task.FromResult(true)));
    }

    [Fact]
    public void PlanLayoutCommand_RejectsNullApply()
    {
        var snapshot = new PlanLayoutSnapshot(Guid.NewGuid(), 0, 0, 100, 80, 0);

        Assert.Throws<ArgumentNullException>(() => new PlanLayoutCommand(
            snapshot,
            snapshot,
            null!));
    }

    [Fact]
    public async Task UndoAndRedo_ApplyAllChangesInOrder()
    {
        var history = new PlanLayoutHistory();
        var applied = new List<decimal>();
        var first_id = Guid.NewGuid();
        var second_id = Guid.NewGuid();
        var command = new PlanLayoutCommand(
            [
                new PlanLayoutChange(
                    new PlanLayoutSnapshot(first_id, 10, 0, 100, 80, 0),
                    new PlanLayoutSnapshot(first_id, 20, 0, 100, 80, 0)),
                new PlanLayoutChange(
                    new PlanLayoutSnapshot(second_id, 30, 0, 100, 80, 0),
                    new PlanLayoutSnapshot(second_id, 40, 0, 100, 80, 0))
            ],
            snapshot =>
            {
                applied.Add(snapshot.PositionX);
                return Task.FromResult(true);
            });

        history.Record(command);

        Assert.True(await history.UndoAsync());
        Assert.Equal([10m, 30m], applied);

        applied.Clear();
        Assert.True(await history.RedoAsync());
        Assert.Equal([20m, 40m], applied);
    }

    [Fact]
    public async Task Undo_KeepsTheCommandWhenApplyingFails()
    {
        var history = new PlanLayoutHistory();
        var applied = new List<decimal>();
        history.Record(CreateCommand(10, 20, applied, can_apply: _ => false));

        Assert.False(await history.UndoAsync());

        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Empty(applied);
    }

    [Fact]
    public async Task Redo_KeepsTheCommandWhenApplyingFails()
    {
        var history = new PlanLayoutHistory();
        var applied = new List<decimal>();
        history.Record(CreateCommand(10, 20, applied, can_apply: position_x => position_x != 20));

        Assert.True(await history.UndoAsync());
        Assert.True(history.CanRedo);

        Assert.False(await history.RedoAsync());

        Assert.True(history.CanRedo);
        Assert.False(history.CanUndo);
        Assert.Equal(10m, Assert.Single(applied));
    }

    [Fact]
    public async Task UndoAndRedo_ReturnFalseWhenThereIsNothingToDo()
    {
        var history = new PlanLayoutHistory();

        Assert.False(await history.UndoAsync());
        Assert.False(await history.RedoAsync());
    }

    [Fact]
    public async Task Clear_RemovesBothStacks()
    {
        var history = new PlanLayoutHistory();
        var applied = new List<decimal>();
        history.Record(CreateCommand(10, 20, applied));
        Assert.True(await history.UndoAsync());
        Assert.True(history.CanRedo);

        history.Clear();

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public async Task Record_KeepsOnlyTheMaximumEntries()
    {
        var history = new PlanLayoutHistory();
        var applied = new List<decimal>();
        for (var index = 0; index <= PlanLayoutHistory.maximum_entries; index++)
        {
            history.Record(CreateCommand(index, index + 1, applied));
        }

        for (var index = 0; index < PlanLayoutHistory.maximum_entries; index++)
        {
            Assert.True(await history.UndoAsync());
        }

        Assert.False(history.CanUndo);
        Assert.Equal(PlanLayoutHistory.maximum_entries, applied.Count);
    }

    [Fact]
    public async Task PlanOpeningsCommand_AppliesBeforeOnUndoAndAfterOnRedo()
    {
        var space_id = Guid.NewGuid();
        var before = new PlanOpeningsSnapshot(
            space_id,
            [new SpaceWallInput(0, 0, 400, 0, 8, 250)]);
        var after = new PlanOpeningsSnapshot(space_id, []);
        var applied = new List<int>();
        var command = new PlanOpeningsCommand(before, after, snapshot =>
        {
            applied.Add(snapshot.Walls.Count);
            return Task.FromResult(true);
        });

        Assert.True(await command.UndoAsync());
        Assert.True(await command.RedoAsync());

        Assert.Equal([1, 0], applied);
    }

    [Fact]
    public void PlanOpeningsCommand_RejectsNullArguments()
    {
        var snapshot = new PlanOpeningsSnapshot(Guid.NewGuid(), []);

        Assert.Throws<ArgumentNullException>(() => new PlanOpeningsCommand(
            null!,
            snapshot,
            _ => Task.FromResult(true)));
        Assert.Throws<ArgumentNullException>(() => new PlanOpeningsCommand(
            snapshot,
            null!,
            _ => Task.FromResult(true)));
        Assert.Throws<ArgumentNullException>(() => new PlanOpeningsCommand(
            snapshot,
            snapshot,
            null!));
    }

    private static PlanLayoutCommand CreateCommand(
        decimal before_position_x,
        decimal after_position_x,
        List<decimal> applied,
        Func<decimal, bool>? can_apply = null)
    {
        var before = CreateSnapshot(before_position_x);
        var after = CreateSnapshot(after_position_x);
        return new PlanLayoutCommand(before, after, snapshot =>
        {
            if (can_apply is not null && !can_apply(snapshot.PositionX))
            {
                return Task.FromResult(false);
            }

            applied.Add(snapshot.PositionX);
            return Task.FromResult(true);
        });
    }

    private static PlanLayoutSnapshot CreateSnapshot(decimal position_x) =>
        new(Guid.NewGuid(), position_x, 0, 100, 80, 0);
}
