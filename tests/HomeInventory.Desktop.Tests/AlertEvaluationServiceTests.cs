using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Desktop.Services;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class AlertEvaluationServiceTests
{
    [Fact]
    public void Constructor_NonPositiveInterval_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AlertEvaluationService(_ => Task.FromResult(SuccessResult()), TimeSpan.Zero));
    }

    [Fact]
    public void Constructor_WithoutInterval_UsesOneHour()
    {
        var service = new AlertEvaluationService(_ => Task.FromResult(SuccessResult()));

        Assert.Equal(TimeSpan.FromHours(1), service.Interval);
        Assert.False(service.IsRunning);
    }

    [Fact]
    public async Task EvaluateOnceAsync_Success_StoresLastResult()
    {
        var service = new AlertEvaluationService(_ => Task.FromResult(SuccessResult()));

        await service.EvaluateOnceAsync();

        Assert.NotNull(service.LastResult);
        Assert.Equal(2, service.LastResult!.CreatedCount);
    }

    [Fact]
    public async Task EvaluateOnceAsync_Failure_ReportsErrorWithoutThrowing()
    {
        var errors = new List<Exception>();
        var service = new AlertEvaluationService(
            _ => Task.FromResult(Result<AlertEvaluationResult>.Failure(
                new Error("alerts.failed", "Fallo de prueba", ErrorType.Validation))),
            on_error: errors.Add);

        await service.EvaluateOnceAsync();

        Assert.Null(service.LastResult);
        var error = Assert.Single(errors);
        Assert.Contains("alerts.failed", error.Message);
    }

    [Fact]
    public async Task EvaluateOnceAsync_UnexpectedException_ReportsErrorWithoutThrowing()
    {
        var errors = new List<Exception>();
        var service = new AlertEvaluationService(
            _ => throw new InvalidOperationException("sin base"),
            on_error: errors.Add);

        await service.EvaluateOnceAsync();

        Assert.Equal("sin base", Assert.Single(errors).Message);
    }

    [Fact]
    public async Task Start_EvaluatesOnStartupAndPeriodically_UntilStopped()
    {
        var evaluation_count = 0;
        var two_evaluations = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var service = new AlertEvaluationService(
            _ =>
            {
                if (Interlocked.Increment(ref evaluation_count) >= 2)
                {
                    two_evaluations.TrySetResult();
                }

                return Task.FromResult(SuccessResult());
            },
            TimeSpan.FromMilliseconds(20));

        service.Start();
        service.Start();

        Assert.True(service.IsRunning);
        await two_evaluations.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await service.StopAsync();

        Assert.False(service.IsRunning);
        var count_after_stop = Volatile.Read(ref evaluation_count);
        await Task.Delay(100);
        Assert.Equal(count_after_stop, Volatile.Read(ref evaluation_count));
    }

    [Fact]
    public async Task StopAsync_NotStarted_DoesNothing()
    {
        var service = new AlertEvaluationService(_ => Task.FromResult(SuccessResult()));

        await service.StopAsync();
        await service.DisposeAsync();

        Assert.False(service.IsRunning);
    }

    [Fact]
    public async Task Create_WithRealDatabase_EvaluatesWithoutErrors()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var errors = new List<Exception>();
        var service = AlertEvaluationService.Create(context.Database, errors.Add);

        await service.EvaluateOnceAsync();

        Assert.Empty(errors);
        Assert.NotNull(service.LastResult);
    }

    private static Result<AlertEvaluationResult> SuccessResult() =>
        Result<AlertEvaluationResult>.Success(new AlertEvaluationResult(2, 0, 1));
}
