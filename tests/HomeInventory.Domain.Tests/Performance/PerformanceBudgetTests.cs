using System.Diagnostics;
using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace HomeInventory.Domain.Tests.Performance;

/// <summary>
/// Mediciones de T-12.01 contra los presupuestos del documento 11 §6 con
/// 10.000 y 50.000 artículos generados sobre SQLite real (FTS5 incluido).
/// Cada operación se ejecuta una vez para calentar y luego se toma la mejor
/// de tres; los tiempos se escriben en la salida de la prueba.
/// </summary>
[Trait("Category", "Performance")]
public sealed class PerformanceBudgetTests
{
    private const int measured_runs = 3;

    private const int level_space_count = 500;

    private readonly ITestOutputHelper _output;

    public PerformanceBudgetTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(10_000, 200)]
    [InlineData(50_000, 500)]
    public async Task Budgets_WithGeneratedInventory_AreMet(int item_count, int search_budget_milliseconds)
    {
        SQLitePCL.Batteries_V2.Init();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var household_id = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using (var setup_context = new AppDbContext(options, household_id))
        {
            await setup_context.Database.EnsureCreatedAsync();
            var generation = await new TestDataGenerator().GenerateAsync(
                setup_context,
                new TestDataOptions(item_count, Seed: 7, IndexInFts: true));
            _output.WriteLine($"{item_count} artículos generados en {generation.Elapsed.TotalSeconds:0.0} s.");
            await AddFurnitureAsync(setup_context, level_space_count);
        }

        await using var db_context = new AppDbContext(options, household_id);
        var clock = new SystemClock();
        var search_handler = new SearchItemsHandler(db_context, new Fts5SearchService(db_context), clock);

        var search_milliseconds = await MeasureAsync("Búsqueda «arroz»", async () =>
        {
            var result = await search_handler.HandleAsync(new SearchItemsQuery("arroz"));
            Assert.True(result.IsSuccess);
            Assert.NotEmpty(result.Value!.Results);
        });
        var prefix_milliseconds = await MeasureAsync("Búsqueda mientras se escribe «destorn»", async () =>
        {
            var result = await search_handler.HandleAsync(new SearchItemsQuery("destorn"));
            Assert.True(result.IsSuccess);
            Assert.NotEmpty(result.Value!.Results);
        });

        var home_id = await db_context.Spaces
            .Where(space => space.Type == SpaceType.Home)
            .Select(space => space.Id)
            .FirstAsync();
        var contents_handler = new GetSpaceContentsHandler(db_context);
        var layout_handler = new GetSpaceLayoutHandler(db_context, new SpaceLayoutService());
        var level_milliseconds = await MeasureAsync($"Abrir el nivel de la casa con más de {level_space_count} espacios (contenido y diseño)", async () =>
        {
            Assert.True((await contents_handler.HandleAsync(new GetSpaceContentsQuery(home_id))).IsSuccess);
            Assert.True((await layout_handler.HandleAsync(new GetSpaceLayoutQuery(home_id))).IsSuccess);
        });

        var first_evaluation = Stopwatch.StartNew();
        Assert.True((await new EvaluateAlertsHandler(db_context, clock).HandleAsync()).IsSuccess);
        _output.WriteLine($"Primera evaluación de alertas (crea los avisos): {first_evaluation.ElapsedMilliseconds} ms.");

        var alerts_milliseconds = await MeasureAsync("Evaluación de alertas", async () =>
        {
            db_context.ChangeTracker.Clear();
            var result = await new EvaluateAlertsHandler(db_context, clock).HandleAsync();
            Assert.True(result.IsSuccess, result.Error?.Message);
        });

        Assert.True(search_milliseconds < search_budget_milliseconds, $"Búsqueda: {search_milliseconds} ms");
        Assert.True(prefix_milliseconds < search_budget_milliseconds, $"Búsqueda parcial: {prefix_milliseconds} ms");
        Assert.True(level_milliseconds < 1_000, $"Nivel: {level_milliseconds} ms");
        Assert.True(alerts_milliseconds < 2_000, $"Alertas: {alerts_milliseconds} ms");
    }

    /// <summary>Agrega muebles en la primera habitación para medir un nivel grande.</summary>
    private static async Task AddFurnitureAsync(AppDbContext db_context, int furniture_count)
    {
        var room = await db_context.Spaces.FirstAsync(space => space.Type == SpaceType.Room);
        for (var index = 0; index < furniture_count; index++)
        {
            var furniture = Space.Create(
                db_context.HouseholdId,
                SpaceType.Furniture,
                $"Mueble de medición {index + 1}",
                SpaceType.Room,
                room.Id).Value!;
            db_context.Spaces.Add(furniture);
        }

        await db_context.SaveChangesAsync();
    }

    private async Task<long> MeasureAsync(string operation, Func<Task> action)
    {
        await action();
        var best_milliseconds = long.MaxValue;
        for (var run = 0; run < measured_runs; run++)
        {
            var stopwatch = Stopwatch.StartNew();
            await action();
            best_milliseconds = Math.Min(best_milliseconds, stopwatch.ElapsedMilliseconds);
        }

        _output.WriteLine($"{operation}: {best_milliseconds} ms (mejor de {measured_runs}).");
        return best_milliseconds;
    }
}
