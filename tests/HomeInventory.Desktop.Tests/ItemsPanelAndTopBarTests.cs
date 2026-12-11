using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Application.Items;
using HomeInventory.Application.Search;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Items;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// T-12.08: panel «Artículos» con filtros, barra superior reordenada (sin
/// «+ Artículo» ni «+ Espacio», con Auditoría para administradores), icono
/// del buscador y recuadro de selección del plano 2D.
/// </summary>
public sealed class ItemsPanelAndTopBarTests
{
    [Fact]
    public async Task ItemsBrowser_CountsAndFiltersByStatusCategoryAndText()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateItemAsync(room_id, "Arroz", quantity: 1, minimum_stock: 3);
        await context.CreateItemAsync(room_id, "Azúcar", quantity: 0, minimum_stock: 1);
        await context.CreateItemAsync(room_id, "Taladro", quantity: 1, category_name: "Herramientas");
        await CreateExpiringItemAsync(context, room_id, "Yogur", days_left: 2);

        var view_model = new ItemsBrowserViewModel(context.Service);
        await view_model.InitializeAsync();

        Assert.Equal(4, view_model.AllCount);
        Assert.Equal(1, view_model.ExpiringCount);
        Assert.Equal(1, view_model.LowStockCount);
        Assert.Equal(1, view_model.OutOfStockCount);
        Assert.True(view_model.HasExpiring);
        Assert.True(view_model.HasOutOfStock);
        Assert.Equal("4 artículos", view_model.CountLabel);
        Assert.Equal(["Arroz", "Azúcar", "Taladro", "Yogur"], view_model.Rows.Select(row => row.Name));

        view_model.IsExpiringFilter = true;
        var yogur = Assert.Single(view_model.Rows);
        Assert.Equal("Vence en 2 días", yogur.StatusLabel);
        Assert.True(yogur.HasStatus);
        Assert.False(yogur.IsCritical);

        view_model.IsOutOfStockFilter = true;
        var azucar = Assert.Single(view_model.Rows);
        Assert.Equal("Sin stock", azucar.StatusLabel);
        Assert.True(azucar.IsCritical);
        Assert.Equal("Sin ubicación", azucar.LocationLabel);

        view_model.IsLowStockFilter = true;
        var arroz = Assert.Single(view_model.Rows);
        Assert.Equal("Stock bajo · mín. 3", arroz.StatusLabel);
        Assert.Equal("Casa › Cocina", arroz.LocationLabel);

        view_model.IsAllFilter = true;
        view_model.SelectedCategory = view_model.Categories.Single(option => option.Label == "Herramientas");
        var taladro = Assert.Single(view_model.Rows);
        Assert.False(taladro.HasStatus);
        Assert.Equal(1, view_model.AllCount);
        Assert.Equal(0, view_model.ExpiringCount);

        view_model.SelectedCategory = view_model.Categories[0];
        view_model.SearchText = "cocina";
        Assert.Equal(3, view_model.Rows.Count);
        view_model.SearchText = "no existe";
        Assert.True(view_model.IsEmpty);
        Assert.True(view_model.HasNoMatches);
        Assert.False(view_model.HasNoItems);
        Assert.Equal("Ningún artículo", view_model.CountLabel);

        view_model.IsOutOfStockFilter = true;
        view_model.ClearFiltersCommand.Execute(null);
        Assert.True(view_model.IsAllFilter);
        Assert.True(view_model.IsSearchTextEmpty);
        Assert.Null(view_model.SelectedCategory.Id);
        Assert.Equal(4, view_model.Rows.Count);
    }

    [Fact]
    public async Task ItemsBrowser_PickingAnItem_RaisesItemPickedWithSearchData()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(room_id, "Arroz", quantity: 5, unit: UnitOfMeasure.Kilogram);
        var view_model = new ItemsBrowserViewModel(context.Service);
        await view_model.InitializeAsync();
        var picked = 0;
        view_model.ItemPicked += (_, _) => picked++;

        view_model.OpenItemCommand.Execute(null);
        Assert.Equal(0, picked);

        view_model.OpenItemCommand.Execute(view_model.Rows[0]);

        Assert.Equal(1, picked);
        var search_result = view_model.PickedItem!.ToSearchResult();
        Assert.Equal(item_id, search_result.ItemId);
        Assert.Equal("Casa › Cocina", search_result.LocationPath);
        Assert.Equal(5, search_result.TotalQuantity);
        Assert.Equal(UnitOfMeasure.Kilogram, search_result.Unit);
        Assert.Equal("5 kg", view_model.PickedItem.QuantityLabel);
    }

    [Fact]
    public async Task ItemsBrowser_EmptyHousehold_ShowsNoItemsMessage()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new ItemsBrowserViewModel(context.Service);

        await view_model.InitializeAsync();

        Assert.True(view_model.HasNoItems);
        Assert.False(view_model.HasNoMatches);
        Assert.False(view_model.HasError);
        Assert.Contains(view_model.Categories, option => option.Label == "Comida");
    }

    [Fact]
    public async Task OpenItemsCommand_LocatesThePickedItem_AndAuditOpensItsPanel()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(room_id, "Arroz", quantity: 2);
        await context.ViewModel.InitializeAsync();

        await context.ViewModel.OpenItemsCommand.ExecuteAsync();
        Assert.Null(context.ViewModel.SelectedItem);

        context.Dialogs.ItemsPanelResults.Enqueue(
            new SearchResultDto(item_id, "Arroz", "Comida", "Casa › Cocina", 2, UnitOfMeasure.Unit));
        await context.ViewModel.OpenItemsCommand.ExecuteAsync();

        Assert.Equal(2, context.Dialogs.ItemsPanelOpenCount);
        Assert.Equal(item_id, context.ViewModel.SelectedItem?.Detail.Item.Id);

        await context.ViewModel.OpenAuditCommand.ExecuteAsync();
        Assert.Equal(1, context.Dialogs.AuditPanelOpenCount);
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public async Task ItemsAndAuditPanels_LoadWithTheThemeAndTheirData(string theme_name)
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateItemAsync(room_id, "Arroz", quantity: 0);
        await CreateExpiringItemAsync(context, room_id, "Yogur", days_left: -1);
        var items = new ItemsBrowserViewModel(context.Service);
        await items.InitializeAsync();

        TopBarPanelsSmokeTests.RenderOnStaThread(theme_name, ("ItemsPanel.xaml", items), ("AuditPanel.xaml", null));
    }

    [Fact]
    public void TopBar_HasNoCreateButtons_AndShowsItemsLoansAndAdminAudit()
    {
        var top_bar = ReadTopBarMarkup();

        Assert.DoesNotContain("AddItemCommand", top_bar, StringComparison.Ordinal);
        Assert.DoesNotContain("AddSpaceCommand", top_bar, StringComparison.Ordinal);

        // Orden por uso: funciones principales, vista, administración y lo personal al final.
        string[] expected_order =
        [
            "OpenItemsCommand",
            "OpenLoansCommand",
            "RefreshCommand",
            "ToggleThemeCommand",
            "OpenAuditCommand",
            "OpenSecurityCommand",
            "OpenPreferencesCommand",
            "OpenNotificationsCommand",
            "ChangePasswordCommand"
        ];
        var positions = expected_order.Select(command => top_bar.IndexOf(command, StringComparison.Ordinal)).ToList();
        Assert.All(positions, position => Assert.True(position >= 0));
        Assert.Equal(positions.OrderBy(position => position), positions);

        // Auditoría y seguridad comparten el grupo que solo ven los administradores.
        var admin_group_start = top_bar.LastIndexOf("CanManageSecurity", positions[4], StringComparison.Ordinal);
        Assert.True(admin_group_start > positions[3]);
    }

    [Fact]
    public void SearchResults_ShowAnItemIcon_NotAMoveGrip()
    {
        var markup = File.ReadAllText(Path.Combine(DesktopFolder(), "MainWindow.xaml"));
        var popup_start = markup.IndexOf("x:Name=\"SearchResultsList\"", StringComparison.Ordinal);
        var popup_end = markup.IndexOf("</Popup>", popup_start, StringComparison.Ordinal);
        var results_template = markup[popup_start..popup_end];

        Assert.DoesNotContain("⠿", results_template, StringComparison.Ordinal);
        Assert.DoesNotContain("SizeAll", results_template, StringComparison.Ordinal);
        Assert.Contains("IconBoxGeometry", results_template, StringComparison.Ordinal);
    }

    [Fact]
    public void PlanSelectionRectangle_StartsAtThePressedPoint_NotAtTheCenter()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var rectangle = new System.Windows.Shapes.Rectangle();
                var plan = new Grid { Width = 1000, Height = 800 };
                plan.Children.Add(rectangle);

                // Arrastre hacia arriba y a la izquierda: el recuadro va del punto actual al de origen.
                MainWindow.PlaceSelectionRectangle(rectangle, new Rect(new Point(300, 200), new Point(120, 90)));
                plan.Measure(new Size(1000, 800));
                plan.Arrange(new Rect(0, 0, 1000, 800));

                var top_left = rectangle.TranslatePoint(new Point(0, 0), plan);
                Assert.Equal(120, top_left.X, 3);
                Assert.Equal(90, top_left.Y, 3);
                Assert.Equal(180, rectangle.ActualWidth, 3);
                Assert.Equal(110, rectangle.ActualHeight, 3);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    private static async Task CreateExpiringItemAsync(
        DesktopTestContext context,
        Guid space_id,
        string name,
        int days_left)
    {
        var categories = await context.Service.GetCategoriesAsync();
        var food = categories.Value!.First(category => category.Name == "Comida");
        var result = await context.Service.CreateItemAsync(new CreateItemCommand(
            food.Id,
            name,
            string.Empty,
            UnitOfMeasure.Unit,
            0,
            space_id,
            1,
            DateOnly.FromDateTime(DateTime.Today.AddDays(days_left))));
        Assert.True(result.IsSuccess, result.Error?.Message);
    }

    private static string ReadTopBarMarkup()
    {
        var markup = File.ReadAllText(Path.Combine(DesktopFolder(), "MainWindow.xaml"));
        var start = markup.IndexOf("<StackPanel Grid.Column=\"2\" Orientation=\"Horizontal\"", StringComparison.Ordinal);
        var end = markup.IndexOf("<!-- Contenido principal -->", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "No se encontró la barra superior.");
        return markup[start..end];
    }

    private static string DesktopFolder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HomeInventory.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(
            directory?.FullName ?? throw new DirectoryNotFoundException("No se encontró HomeInventory.sln."),
            "src",
            "HomeInventory.Desktop");
    }
}
