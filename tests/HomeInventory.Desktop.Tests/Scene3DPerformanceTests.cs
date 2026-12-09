using System.Diagnostics;
using System.Threading;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using HomeInventory.Domain.Spaces;
using Xunit;
using Xunit.Abstractions;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Comprueba que la escena 3D sigue siendo usable con más de 300 cajas, el
/// tamaño que fija T-9.06. Los límites son holgados a propósito: detectan una
/// regresión de orden cuadrático sin depender de la velocidad exacta del equipo.
/// </summary>
public sealed class Scene3DPerformanceTests
{
    private const int room_count = 20;
    private const int furniture_per_room = 15;
    private const int minimum_box_count = 300;
    private const long geometry_budget_milliseconds = 1_500;
    private const long view_model_budget_milliseconds = 500;
    private const long view_load_budget_milliseconds = 2_000;

    private readonly ITestOutputHelper _output;

    public Scene3DPerformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void VisualBuilder_WithMoreThan300Boxes_StaysWithinTheBudget()
    {
        var (layout, root_id) = CreateLargeLayout();
        var boxes = Scene3DSceneBuilder.Build(layout, root_id);
        Assert.True(
            boxes.Count >= minimum_box_count,
            $"La escena de prueba debería tener al menos {minimum_box_count} cajas y tiene {boxes.Count}.");

        // Calentamiento: la primera construcción paga la inicialización de WPF.
        _ = Scene3DVisualBuilder.Build(boxes);

        var watch = Stopwatch.StartNew();
        var visuals = Scene3DVisualBuilder.Build(boxes);
        watch.Stop();

        _output.WriteLine(
            $"Geometría de {visuals.Count} cajas: {watch.ElapsedMilliseconds} ms.");
        Assert.Equal(boxes.Count, visuals.Count);
        Assert.True(
            watch.ElapsedMilliseconds < geometry_budget_milliseconds,
            $"La geometría de {visuals.Count} cajas tardó {watch.ElapsedMilliseconds} ms "
            + $"y el presupuesto es {geometry_budget_milliseconds} ms.");
    }

    [Fact]
    public void ViewModel_WithMoreThan300Boxes_StaysWithinTheBudget()
    {
        var (layout, root_id) = CreateLargeLayout();
        var item_counts = BuildItemCounts(layout);

        // Calentamiento del planificador de paredes y cámaras.
        _ = new Scene3DViewModel(layout, root_id, item_counts: item_counts);

        var watch = Stopwatch.StartNew();
        var view_model = new Scene3DViewModel(layout, root_id, item_counts: item_counts);
        watch.Stop();

        _output.WriteLine(
            $"ViewModel con {view_model.Boxes.Count} cajas y {view_model.Markers.Count} marcadores: "
            + $"{watch.ElapsedMilliseconds} ms.");
        Assert.True(view_model.Boxes.Count >= minimum_box_count);
        Assert.True(view_model.Markers.Count >= minimum_box_count);
        Assert.True(
            watch.ElapsedMilliseconds < view_model_budget_milliseconds,
            $"El ViewModel de {view_model.Boxes.Count} cajas tardó {watch.ElapsedMilliseconds} ms "
            + $"y el presupuesto es {view_model_budget_milliseconds} ms.");
    }

    [Fact]
    public void Scene3DView_LoadWithMoreThan300Boxes_StaysWithinTheBudget()
    {
        Exception? error = null;
        long elapsed_milliseconds = 0;
        var visual_count = 0;

        var thread = new Thread(() =>
        {
            try
            {
                var (layout, root_id) = CreateLargeLayout();
                var view = new Scene3DView();

                var watch = Stopwatch.StartNew();
                view.Load(layout, root_id);
                watch.Stop();
                elapsed_milliseconds = watch.ElapsedMilliseconds;

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                visual_count = viewport.Children
                    .OfType<ModelVisual3D>()
                    .Count(visual => visual.Content is Model3DGroup or GeometryModel3D);
                Assert.True(
                    visual_count >= minimum_box_count,
                    $"La vista solo dibujó {visual_count} visuales de caja.");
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
        _output.WriteLine(
            $"Carga de la vista con {visual_count} cajas: {elapsed_milliseconds} ms.");
        Assert.True(
            elapsed_milliseconds < view_load_budget_milliseconds,
            $"La carga de {visual_count} cajas tardó {elapsed_milliseconds} ms "
            + $"y el presupuesto es {view_load_budget_milliseconds} ms.");
    }

    private static IReadOnlyDictionary<Guid, int> BuildItemCounts(
        IReadOnlyList<SpaceLayoutItemDto> layout) =>
        layout
            .Where(space => space.Type == SpaceType.Furniture)
            .ToDictionary(space => space.Id, _ => 1);

    /// <summary>
    /// Casa con 20 habitaciones, 15 muebles por habitación y un estante dentro
    /// del primer mueble de cada habitación. Total: 361 cajas más el piso.
    /// </summary>
    private static (IReadOnlyList<SpaceLayoutItemDto> Layout, Guid RootId) CreateLargeLayout()
    {
        var layout = new List<SpaceLayoutItemDto>(
            1 + room_count + (room_count * furniture_per_room) + room_count);
        var root = new SpaceLayoutItemDto(
            Guid.NewGuid(),
            null,
            SpaceType.Home,
            "Casa",
            "#FFFFFF",
            0,
            0,
            0,
            2400,
            300,
            2400,
            0);
        layout.Add(root);

        for (var room_index = 0; room_index < room_count; room_index++)
        {
            var room_x = 50 + ((room_index % 5) * 460);
            var room_z = 50 + ((room_index / 5) * 460);
            var room = new SpaceLayoutItemDto(
                Guid.NewGuid(),
                root.Id,
                SpaceType.Room,
                $"Habitación {room_index + 1}",
                "#4466AA",
                room_x,
                0,
                room_z,
                420,
                260,
                420,
                0);
            layout.Add(room);

            Guid? first_furniture_id = null;
            for (var furniture_index = 0; furniture_index < furniture_per_room; furniture_index++)
            {
                var furniture = new SpaceLayoutItemDto(
                    Guid.NewGuid(),
                    room.Id,
                    SpaceType.Furniture,
                    $"Mueble {room_index + 1}.{furniture_index + 1}",
                    furniture_index % 2 == 0 ? "#AA6644" : "#44AA66",
                    room_x + 20 + ((furniture_index % 3) * 130),
                    0,
                    room_z + 20 + ((furniture_index / 3) * 80),
                    110,
                    120,
                    70,
                    furniture_index % 4 == 0 ? 15 : 0);
                layout.Add(furniture);
                first_furniture_id ??= furniture.Id;
            }

            layout.Add(new SpaceLayoutItemDto(
                Guid.NewGuid(),
                first_furniture_id,
                SpaceType.Shelf,
                $"Estante {room_index + 1}",
                "#6699CC",
                room_x + 30,
                10,
                room_z + 30,
                90,
                30,
                50,
                0));
        }

        return (layout, root.Id);
    }
}
