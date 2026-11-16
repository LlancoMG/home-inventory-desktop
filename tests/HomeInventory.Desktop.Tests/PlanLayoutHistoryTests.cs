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
