using System.IO;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Base de datos SQLCipher temporal y fachada real para probar el ViewModel
/// sin sustituir los casos de uso por mocks.
/// </summary>
public sealed class DesktopTestContext : IAsyncDisposable
{
    private DesktopTestContext(
        string data_directory,
        InventoryDatabase database,
        InventoryService service,
        FakeDialogService dialogs,
        FakeThemeService theme,
        FakeClock clock)
    {
        DataDirectory = data_directory;
        Database = database;
        Service = service;
        Dialogs = dialogs;
        Theme = theme;
        Clock = clock;
        ViewModel = new MainViewModel(service, dialogs, theme, clock, TimeSpan.Zero);
    }

    public string DataDirectory { get; }

    public InventoryDatabase Database { get; }

    public InventoryService Service { get; }

    public FakeDialogService Dialogs { get; }

    public FakeThemeService Theme { get; }

    public FakeClock Clock { get; }

    public MainViewModel ViewModel { get; }

    public static async Task<DesktopTestContext> CreateAsync()
    {
        var data_directory = Path.Combine(
            Path.GetTempPath(),
            "home-inventory-desktop-tests",
            Guid.NewGuid().ToString("N"));

        var database = await InventoryDatabase.InitializeAsync(data_directory, seed_demo_data: false);
        var service = new InventoryService(database);
        return new DesktopTestContext(
            data_directory,
            database,
            service,
            new FakeDialogService(),
            new FakeThemeService(),
            new FakeClock());
    }

    public async Task<Guid> CreateHomeAsync(string name = "Casa")
    {
        var result = await Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Home,
            name,
            Width: 2000,
            Height: 300,
            Depth: 1500,
            Color: "#224488"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    public async Task<Guid> CreateRoomAsync(
        Guid home_id,
        string name = "Cocina",
        decimal position_x = 0,
        decimal position_z = 0,
        SpaceShapeKind shape_kind = SpaceShapeKind.Rectangle,
        string shape_points = "")
    {
        var result = await Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Room,
            name,
            home_id,
            Width: 400,
            Height: 300,
            Depth: 400,
            PositionX: position_x,
            PositionZ: position_z,
            Color: "#4466AA",
            ShapeKind: shape_kind,
            ShapePoints: shape_points));

        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    public async Task<Guid> CreateFurnitureAsync(Guid room_id, string name = "Alacena")
    {
        var result = await Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Furniture,
            name,
            room_id,
            Width: 150,
            Height: 200,
            Depth: 60,
            PositionX: 100,
            PositionZ: 100,
            Color: "#886644"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    public async Task<Guid> CreateShelfAsync(Guid furniture_id, string name = "Estante superior")
    {
        var result = await Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Shelf,
            name,
            furniture_id,
            Width: 80,
            Height: 40,
            Depth: 30,
            Color: "#448866"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    public async Task<Guid> CreateBoxAsync(Guid shelf_id, string name = "Caja de herramientas")
    {
        var result = await Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Box,
            name,
            shelf_id,
            Width: 40,
            Height: 30,
            Depth: 30,
            Color: "#995577"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    public async Task<Guid> CreateItemAsync(
        Guid space_id,
        string name,
        decimal quantity = 1,
        string category_name = "Comida",
        decimal minimum_stock = 0,
        UnitOfMeasure unit = UnitOfMeasure.Unit)
    {
        var categories = await Service.GetCategoriesAsync();
        Assert.True(categories.IsSuccess, categories.Error?.Message);

        var category = categories.Value!.First(candidate =>
            string.Equals(candidate.Name, category_name, StringComparison.OrdinalIgnoreCase));

        var result = await Service.CreateItemAsync(new CreateItemCommand(
            category.Id,
            name,
            "Descripción de prueba",
            unit,
            minimum_stock,
            space_id,
            quantity));

        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    public async Task<ItemDetailDto> GetItemDetailAsync(Guid item_id)
    {
        var result = await Service.GetItemDetailAsync(item_id);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    public async Task<Guid> CreateNotificationAsync(
        string title,
        string message = "Mensaje de prueba",
        NotificationType type = NotificationType.LowStock,
        NotificationSeverity severity = NotificationSeverity.Warning,
        Guid? user_id = null)
    {
        await using var db_context = Database.CreateContext();
        var create_result = Notification.Create(
            Database.HouseholdId,
            type,
            severity,
            title,
            message,
            "Item",
            null,
            $"test:{Guid.NewGuid():N}",
            user_id);
        Assert.True(create_result.IsSuccess, create_result.Error?.Message);

        db_context.Notifications.Add(create_result.Value!);
        await db_context.SaveChangesAsync();
        return create_result.Value!.Id;
    }

    public async ValueTask DisposeAsync()
    {
        Database.ClearPool();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(DataDirectory))
                {
                    Directory.Delete(DataDirectory, recursive: true);
                }

                return;
            }
            catch (IOException) when (attempt < 4)
            {
                await Task.Delay(50);
            }
            catch (UnauthorizedAccessException) when (attempt < 4)
            {
                await Task.Delay(50);
            }
        }
    }
}

public sealed class FakeDialogService : IDialogService
{
    public Queue<ItemEditorResult?> ItemResults { get; } = new();

    public Queue<SpaceEditorResult?> SpaceResults { get; } = new();

    public Queue<bool> Confirmations { get; } = new();

    public Queue<string?> TextPrompts { get; } = new();

    public List<(string Title, string InitialValue)> TextPromptRequests { get; } = [];

    public List<string> Errors { get; } = [];

    public List<string> Informations { get; } = [];

    public string? ImagePath { get; set; }

    public bool ChangePasswordResult { get; set; }

    public bool PreferencesResult { get; set; }

    public bool LoansResult { get; set; }

    public int LoansOpenCount { get; private set; }

    public bool NotificationsResult { get; set; }

    public int NotificationsOpenCount { get; private set; }

    public List<(
        IReadOnlyList<SpaceLayoutItemDto> Layout,
        Guid ViewedSpaceId,
        Guid? HighlightSpaceId)> Scene3DOpens
    { get; } = [];

    public ItemEditorContext? LastItemContext { get; private set; }

    public SpaceEditorContext? LastSpaceContext { get; private set; }

    public bool Confirm(string title, string message) =>
        Confirmations.Count == 0 || Confirmations.Dequeue();

    public string? PromptText(string title, string message, string initial_value)
    {
        TextPromptRequests.Add((title, initial_value));
        return TextPrompts.Count == 0 ? initial_value : TextPrompts.Dequeue();
    }

    public void ShowError(string message) => Errors.Add(message);

    public void ShowInfo(string message) => Informations.Add(message);

    public string? PickImageFile() => ImagePath;

    public ItemEditorResult? ShowItemEditor(ItemEditorContext context)
    {
        LastItemContext = context;
        return ItemResults.Count == 0 ? null : ItemResults.Dequeue();
    }

    public SpaceEditorResult? ShowSpaceEditor(SpaceEditorContext context)
    {
        LastSpaceContext = context;
        return SpaceResults.Count == 0 ? null : SpaceResults.Dequeue();
    }

    public bool ShowChangePassword() => ChangePasswordResult;

    public bool ShowPreferences() => PreferencesResult;

    /// <summary>Artículos que devuelve, en orden, el panel «Artículos».</summary>
    public Queue<HomeInventory.Application.Search.SearchResultDto?> ItemsPanelResults { get; } = new();

    public int ItemsPanelOpenCount { get; private set; }

    public int AuditPanelOpenCount { get; private set; }

    public Task<HomeInventory.Application.Search.SearchResultDto?> ShowItemsPanelAsync()
    {
        ItemsPanelOpenCount++;
        return Task.FromResult(ItemsPanelResults.Count == 0 ? null : ItemsPanelResults.Dequeue());
    }

    public Task ShowAuditPanelAsync()
    {
        AuditPanelOpenCount++;
        return Task.CompletedTask;
    }

    public bool ShowLoans()
    {
        LoansOpenCount++;
        return LoansResult;
    }

    public bool ShowNotifications()
    {
        NotificationsOpenCount++;
        return NotificationsResult;
    }

    public void ShowScene3D(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        Guid? highlight_space_id = null) =>
        Scene3DOpens.Add((layout, viewed_space_id, highlight_space_id));
}

public sealed class FakeThemeService : IThemeService
{
    public bool IsDark { get; private set; } = true;

    public int ToggleCount { get; private set; }

    public void Toggle()
    {
        IsDark = !IsDark;
        ToggleCount++;
    }

    public void Apply(bool is_dark)
    {
        IsDark = is_dark;
        ApplyCount++;
    }

    public int ApplyCount { get; private set; }
}

public sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 10, 28, 12, 0, 0, TimeSpan.Zero);
}
