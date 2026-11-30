using HomeInventory.Api.Notifications;
using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HomeInventory.Api.Tests.Notifications;

public sealed class AlertEvaluationBackgroundServiceTests : IDisposable
{
    private static readonly DateTimeOffset now = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly DbContextOptions<AppDbContext> _options;

    public AlertEvaluationBackgroundServiceTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var db_context = new AppDbContext(_options, _household_id);
        db_context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    // --- Opciones y registro ---

    [Fact]
    public void Options_DefaultValues_RunOnStartupEveryHour()
    {
        var options = new AlertEvaluationOptions();

        options.Validate();
        Assert.Equal(TimeSpan.FromHours(1), options.Interval);
        Assert.Equal(AlertEvaluationOptions.default_interval, options.Interval);
        Assert.True(options.RunOnStartup);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Options_IntervalNotPositive_Throws(int seconds)
    {
        var options = new AlertEvaluationOptions { Interval = TimeSpan.FromSeconds(seconds) };

        Assert.Throws<ArgumentOutOfRangeException>(options.Validate);
    }

    [Fact]
    public void AddHomeInventoryAlertEvaluation_RegistersOptionsAndHostedService()
    {
        var options = new AlertEvaluationOptions { Interval = TimeSpan.FromMinutes(5) };
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddHomeInventoryAlertEvaluation(options);
        using var provider = services.BuildServiceProvider();

        Assert.Same(options, provider.GetRequiredService<AlertEvaluationOptions>());
        var hosted_service = Assert.Single(provider.GetServices<IHostedService>());
        Assert.IsType<AlertEvaluationBackgroundService>(hosted_service);
    }

    [Fact]
    public void AddHomeInventoryAlertEvaluation_CalledTwice_RegistersOneService()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddHomeInventoryAlertEvaluation();
        services.AddHomeInventoryAlertEvaluation();
        using var provider = services.BuildServiceProvider();

        Assert.Single(provider.GetServices<IHostedService>());
    }

    [Fact]
    public void AddHomeInventoryAlertEvaluation_InvalidInterval_Throws()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            services.AddHomeInventoryAlertEvaluation(
                new AlertEvaluationOptions { Interval = TimeSpan.Zero }));
    }

    // --- Ejecución ---

    [Fact]
    public async Task EvaluateOnceAsync_UsesANewScopeAndCreatesNotifications()
    {
        await SeedLowStockItemAsync();
        var clock = new TestClock(now);
        using var provider = BuildProvider(clock);
        var service = CreateService(provider, new AlertEvaluationOptions());

        var result = await service.EvaluateOnceAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.CreatedCount);
        using var scope = provider.CreateScope();
        var db_context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notification = Assert.Single(await db_context.Notifications.AsNoTracking().ToListAsync());
        Assert.Equal(NotificationType.LowStock, notification.Type);
        Assert.Equal(_household_id, notification.HouseholdId);
    }

    [Fact]
    public async Task StartAsync_RunsTheEvaluationOnStartup()
    {
        await SeedLowStockItemAsync();
        var clock = new TestClock(now);
        using var provider = BuildProvider(clock);
        var logger = new SignalingLogger();
        var service = new AlertEvaluationBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new AlertEvaluationOptions(),
            logger);

        await service.StartAsync(CancellationToken.None);
        await logger.Evaluated.WaitAsync(TimeSpan.FromSeconds(10));
        await service.StopAsync(CancellationToken.None);

        using var scope = provider.CreateScope();
        var db_context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Single(await db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task StartAsync_WithRunOnStartupDisabled_DoesNotEvaluateImmediately()
    {
        await SeedLowStockItemAsync();
        var clock = new TestClock(now);
        using var provider = BuildProvider(clock);
        var service = CreateService(provider, new AlertEvaluationOptions
        {
            RunOnStartup = false,
            Interval = TimeSpan.FromHours(1)
        });

        await service.StartAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(0, clock.Reads);
        using var scope = provider.CreateScope();
        var db_context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Empty(await db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task ExecuteAsync_RepeatsAtTheConfiguredInterval()
    {
        await SeedLowStockItemAsync();
        var clock = new TestClock(now);
        using var provider = BuildProvider(clock);
        var service = CreateService(provider, new AlertEvaluationOptions
        {
            RunOnStartup = false,
            Interval = TimeSpan.FromMilliseconds(20)
        });

        await service.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => clock.Reads >= 2, TimeSpan.FromSeconds(5));
        await service.StopAsync(CancellationToken.None);

        Assert.True(clock.Reads >= 2);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTheScopeFactoryFails_KeepsRunning()
    {
        var service = new AlertEvaluationBackgroundService(
            new ThrowingScopeFactory(),
            new AlertEvaluationOptions { Interval = TimeSpan.FromMilliseconds(10) },
            NullLogger<AlertEvaluationBackgroundService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(100);
        var still_running = service.ExecuteTask is { IsCompleted: false };
        await service.StopAsync(CancellationToken.None);

        Assert.True(still_running);
    }

    [Fact]
    public async Task ExecuteAsync_WhenStoppedImmediately_EndsCleanly()
    {
        var service = new AlertEvaluationBackgroundService(
            new CancelingScopeFactory(),
            new AlertEvaluationOptions { Interval = TimeSpan.FromHours(1) },
            NullLogger<AlertEvaluationBackgroundService>.Instance);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await service.StartAsync(cancellation.Token);
        await service.StopAsync(CancellationToken.None);

        Assert.True(service.ExecuteTask!.IsCompleted);
    }

    private ServiceProvider BuildProvider(IClock clock)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => new AppDbContext(_options, _household_id));
        services.AddScoped<IAppDbContext>(
            provider => provider.GetRequiredService<AppDbContext>());
        services.AddSingleton(clock);
        services.AddScoped<EvaluateAlertsHandler>();
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true });
    }

    private static AlertEvaluationBackgroundService CreateService(
        IServiceProvider provider,
        AlertEvaluationOptions options) =>
        new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            options,
            NullLogger<AlertEvaluationBackgroundService>.Instance);

    private async Task SeedLowStockItemAsync()
    {
        await using var db_context = new AppDbContext(_options, _household_id);
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var category = Category.Create(
            _household_id,
            "Comida",
            "box",
            "#4F8CFF",
            false,
            14).Value!;
        var creation = Item.Create(
            _household_id,
            category.Id,
            "Arroz",
            string.Empty,
            UnitOfMeasure.Unit,
            5,
            space.Id,
            1,
            null,
            null,
            null,
            null).Value!;
        await db_context.Spaces.AddAsync(space);
        await db_context.Categories.AddAsync(category);
        await db_context.Items.AddAsync(creation.Item);
        await db_context.StockLots.AddAsync(creation.FirstLot);
        await db_context.SaveChangesAsync();
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (!condition() && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private sealed class TestClock : IClock
    {
        private int _reads;

        public TestClock(DateTimeOffset now)
        {
            Now = now;
        }

        public DateTimeOffset Now { get; }

        public int Reads => Volatile.Read(ref _reads);

        public DateTimeOffset UtcNow
        {
            get
            {
                Interlocked.Increment(ref _reads);
                return Now;
            }
        }
    }

    private sealed class ThrowingScopeFactory : IServiceScopeFactory
    {
        public IServiceScope CreateScope() =>
            throw new InvalidOperationException("Fallo simulado al crear el ámbito.");
    }

    private sealed class CancelingScopeFactory : IServiceScopeFactory
    {
        public IServiceScope CreateScope() =>
            throw new OperationCanceledException("Evaluación cancelada.");
    }

    /// <summary>Señala cuándo el servicio terminó una evaluación correctamente.</summary>
    private sealed class SignalingLogger : ILogger<AlertEvaluationBackgroundService>
    {
        private readonly TaskCompletionSource _evaluated =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Evaluated => _evaluated.Task;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel log_level) => true;

        public void Log<TState>(
            LogLevel log_level,
            EventId event_id,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (formatter(state, exception).StartsWith("Alertas evaluadas", StringComparison.Ordinal))
            {
                _evaluated.TrySetResult();
            }
        }
    }
}
