using System.Threading;
using HomeInventory.Desktop.Services;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Una sola copia de la app por usuario. El mutex pertenece al hilo que lo
/// toma, así que la «otra copia» se simula desde otro hilo.
/// </summary>
public sealed class SingleInstanceGuardTests
{
    private static readonly TimeSpan short_wait = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void SecondCopy_CannotAcquireWhileTheFirstIsOpen()
    {
        var name = UniqueName();
        using var first = SingleInstanceGuard.TryAcquire(name, TimeSpan.Zero);

        Assert.NotNull(first);
        Assert.False(RunOnOtherThread(() => TryAcquireAndRelease(name, TimeSpan.Zero)));
    }

    [Fact]
    public void AfterTheFirstCloses_ANewCopyCanStart()
    {
        var name = UniqueName();
        SingleInstanceGuard.TryAcquire(name, TimeSpan.Zero)!.Dispose();

        Assert.True(RunOnOtherThread(() => TryAcquireAndRelease(name, TimeSpan.Zero)));
    }

    [Fact]
    public void Restart_WaitsUntilThePreviousCopyCloses()
    {
        var name = UniqueName();
        using var previous_closed = new ManualResetEventSlim();
        using var previous_acquired = new ManualResetEventSlim();
        var previous = new Thread(() =>
        {
            var guard = SingleInstanceGuard.TryAcquire(name, TimeSpan.Zero)!;
            previous_acquired.Set();
            Thread.Sleep(300);
            guard.Dispose();
            previous_closed.Set();
        });
        previous.Start();
        previous_acquired.Wait();

        var acquired = RunOnOtherThread(() => TryAcquireAndRelease(name, TimeSpan.FromSeconds(10)));

        Assert.True(acquired);
        Assert.True(previous_closed.IsSet);
        previous.Join();
    }

    [Fact]
    public void ACopyClosedWithoutReleasing_DoesNotBlockTheNextOne()
    {
        var name = UniqueName();
        // Un hilo que termina sin liberar el mutex equivale a una copia cerrada a la fuerza.
        var crashed = new Thread(() => _ = SingleInstanceGuard.TryAcquire(name, TimeSpan.Zero));
        crashed.Start();
        crashed.Join();

        Assert.True(RunOnOtherThread(() => TryAcquireAndRelease(name, TimeSpan.FromSeconds(1))));
    }

    [Fact]
    public void Signal_AsksTheOpenCopyToShowItsWindow()
    {
        var name = UniqueName();
        using var first = SingleInstanceGuard.TryAcquire(name, TimeSpan.Zero)!;
        using var shown = new SemaphoreSlim(0);
        first.ShowRequested += (_, _) => shown.Release();

        Assert.True(SingleInstanceGuard.SignalExistingInstance(name));
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5)));

        Assert.True(SingleInstanceGuard.SignalExistingInstance(name));
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Signal_WithoutAnOpenCopy_ReturnsFalse()
    {
        Assert.False(SingleInstanceGuard.SignalExistingInstance(UniqueName()));
    }

    [Fact]
    public void Dispose_TwiceDoesNotFail()
    {
        var guard = SingleInstanceGuard.TryAcquire(UniqueName(), short_wait)!;

        guard.Dispose();
        guard.Dispose();
    }

    [Fact]
    public void InvalidName_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => SingleInstanceGuard.TryAcquire(" ", TimeSpan.Zero));
        Assert.Throws<ArgumentException>(() => SingleInstanceGuard.SignalExistingInstance(""));
    }

    [Fact]
    public void RestartArguments_UseTheRestartWait()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), AppRestart.PreviousInstanceTimeout);
        Assert.Equal(1234, AppRestart.ParsePreviousProcessId([AppRestart.wait_for_process_argument, "1234"]));
        Assert.Null(AppRestart.ParsePreviousProcessId([]));
    }

    private static bool TryAcquireAndRelease(string name, TimeSpan wait)
    {
        using var guard = SingleInstanceGuard.TryAcquire(name, wait);
        return guard is not null;
    }

    private static bool RunOnOtherThread(Func<bool> action)
    {
        var result = false;
        var thread = new Thread(() => result = action());
        thread.Start();
        thread.Join();
        return result;
    }

    private static string UniqueName() => $"HomeInventory.Tests.{Guid.NewGuid():N}";
}
