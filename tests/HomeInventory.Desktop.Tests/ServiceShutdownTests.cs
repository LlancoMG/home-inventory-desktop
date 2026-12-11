using System.Collections.Concurrent;
using System.Diagnostics;
using HomeInventory.Desktop.Services;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>Cierre de servicios en paralelo y en segundo plano (T-12.10).</summary>
public sealed class ServiceShutdownTests
{
    [Fact]
    public async Task StopAllAsync_RunsServicesInParallel()
    {
        var delay = TimeSpan.FromMilliseconds(400);
        var started = Stopwatch.GetTimestamp();

        await ServiceShutdown.StopAllAsync(
            [
                ("Uno", async () => await Task.Delay(delay)),
                ("Dos", async () => await Task.Delay(delay)),
                ("Tres", async () => await Task.Delay(delay))
            ],
            (_, _) => { });

        // En serie serían 1,2 s: en paralelo tarda cerca de lo que tarda uno.
        Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromMilliseconds(1000));
    }

    [Fact]
    public async Task StopAllAsync_OneFails_LogsItAndStopsTheOthers()
    {
        var stopped = new ConcurrentBag<string>();
        var errors = new ConcurrentBag<(string Source, Exception Error)>();

        await ServiceShutdown.StopAllAsync(
            [
                ("Asistente", () => throw new InvalidOperationException("falla")),
                ("Alertas", () => { stopped.Add("Alertas"); return ValueTask.CompletedTask; }),
                ("Respaldos", async () => { await Task.Yield(); stopped.Add("Respaldos"); })
            ],
            (source, error) => errors.Add((source, error)));

        Assert.Equal(["Alertas", "Respaldos"], stopped.Order());
        var (failed_source, failed_error) = Assert.Single(errors);
        Assert.Equal("Asistente", failed_source);
        Assert.IsType<InvalidOperationException>(failed_error);
    }

    [Fact]
    public async Task StopAllAsync_DoesNotRunOnTheCallingThread()
    {
        var caller_thread = Environment.CurrentManagedThreadId;
        var stop_thread = 0;

        await ServiceShutdown.StopAllAsync(
            [("Servicio", () => { stop_thread = Environment.CurrentManagedThreadId; return ValueTask.CompletedTask; })],
            (_, _) => { });

        Assert.NotEqual(caller_thread, stop_thread);
    }

    [Fact]
    public async Task StopAllAsync_NoServices_CompletesAtOnce()
    {
        await ServiceShutdown.StopAllAsync([], (_, _) => { });
    }
}
