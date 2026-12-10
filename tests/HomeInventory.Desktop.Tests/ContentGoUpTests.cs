using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Flecha «subir» sobre la tabla de contenido: vuelve al contenedor dentro
/// del plano actual y, desde el espacio completo, al nivel superior.
/// </summary>
public sealed class ContentGoUpTests
{
    [Fact]
    public async Task GoUp_WalksBackFromASubSpace_ToTheViewedSpace_WithoutLeavingThePlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        await context.CreateShelfAsync(furniture_id, "Estante");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        // En la casa, sin selección, no hay nivel superior.
        Assert.Contains("Casa", view_model.ContentTableTitle, StringComparison.Ordinal);
        Assert.False(view_model.ContentGoUpCommand.CanExecute(null));

        await view_model.SelectSharedSpaceAsync(furniture_id);
        Assert.Contains("Alacena", view_model.ContentTableTitle, StringComparison.Ordinal);
        Assert.True(view_model.ContentGoUpCommand.CanExecute(null));
        Assert.Equal("Subir a «Cocina»", view_model.ContentGoUpToolTip);

        await view_model.ContentGoUpCommand.ExecuteAsync();
        Assert.Contains("Cocina", view_model.ContentTableTitle, StringComparison.Ordinal);
        Assert.Equal(room_id, view_model.SelectedPlanSpace?.Id);
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);

        await view_model.ContentGoUpCommand.ExecuteAsync();
        Assert.Contains("Casa", view_model.ContentTableTitle, StringComparison.Ordinal);
        Assert.Null(view_model.SelectedPlanSpace);
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.False(view_model.ContentGoUpCommand.CanExecute(null));
    }

    [Fact]
    public async Task GoUp_FromAWholeSpace_OpensItsContainer()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        Assert.True(view_model.ContentGoUpCommand.CanExecute(null));
        Assert.Equal("Subir a «Casa»", view_model.ContentGoUpToolTip);

        await view_model.ContentGoUpCommand.ExecuteAsync();

        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Contains("Casa", view_model.ContentTableTitle, StringComparison.Ordinal);
    }
}
