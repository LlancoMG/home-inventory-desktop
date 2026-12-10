using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Aviso de la paleta de herramientas: solo aparece con un problema real del
/// dibujo, no con la instrucción que se carga al elegir una forma.
/// </summary>
public sealed class PlanToolHelpTests
{
    [Theory]
    [InlineData(PlanToolKind.Select)]
    [InlineData(PlanToolKind.Rectangle)]
    [InlineData(PlanToolKind.Ellipse)]
    [InlineData(PlanToolKind.Polygon)]
    [InlineData(PlanToolKind.Door)]
    [InlineData(PlanToolKind.Opening)]
    [InlineData(PlanToolKind.Wall)]
    public async Task PlanToolWarning_IsHidden_WhenATool_IsJustSelected(PlanToolKind tool)
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var changed_properties = new List<string?>();
        view_model.PropertyChanged += (_, arguments) => changed_properties.Add(arguments.PropertyName);

        view_model.ActivePlanTool = tool == PlanToolKind.Select ? PlanToolKind.Wall : PlanToolKind.Select;
        changed_properties.Clear();
        view_model.ActivePlanTool = tool;

        Assert.False(view_model.HasPlanToolWarning);
        Assert.Equal(string.Empty, view_model.PlanToolWarning);
        Assert.Contains(nameof(view_model.HasPlanToolWarning), changed_properties);
    }

    [Fact]
    public async Task PlanToolWarning_ShowsTheDraftProblem()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        // Al elegir la forma se carga su instrucción, que no es un aviso.
        view_model.ActivePlanTool = PlanToolKind.Rectangle;
        Assert.False(string.IsNullOrEmpty(view_model.SpaceDraftHint));
        Assert.False(view_model.HasPlanToolWarning);

        // Un rectángulo de un punto es demasiado chico: eso sí es un aviso.
        view_model.BeginSpaceDraftAt(100, 100, SpaceShapeKind.Rectangle);
        await view_model.CompleteSpaceDraftAtAsync(100, 100);

        Assert.True(view_model.HasPlanToolWarning);
        Assert.Equal(view_model.SpaceDraftHint, view_model.PlanToolWarning);
    }
}
