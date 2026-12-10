using System.IO;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Threading;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.Views;
using HomeInventory.Infrastructure.Backup;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class BackupTests
{
    [Fact]
    public async Task InitializeAsync_PendingRestore_BringsBackTheBackedUpData()
    {
        var data_directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        var first = await InventoryDatabase.InitializeAsync(data_directory, seed_demo_data: false);
        var security = new SecurityService(first);
        var backup = (await security.Backups.CreateBackupAsync()).Backup;
        await using (var db_context = first.CreateContext())
        {
            var household = db_context.Households.Single();
            household.UpdateSettings("Casa cambiada", 5, DateTimeOffset.UtcNow);
            await db_context.SaveChangesAsync();
        }

        var request = await security.Backups.RequestRestoreAsync(backup.Path);
        Assert.True(request.IsValid, request.Message);
        first.ClearPool();

        var second = await InventoryDatabase.InitializeAsync(data_directory, seed_demo_data: false);
        try
        {
            await using var db_context = second.CreateContext();
            Assert.Equal(RestoreStatus.Restored, second.Restore.Status);
            Assert.Equal("Mi hogar", db_context.Households.Single().Name);
            Assert.Contains("Se restauró", SecurityService.DescribeRestore(second.Restore));
        }
        finally
        {
            second.ClearPool();
            Directory.Delete(data_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(RestoreStatus.NotRequested, null)]
    [InlineData(RestoreStatus.Restored, "Se restauró")]
    [InlineData(RestoreStatus.Failed, "No se restauró")]
    public void DescribeRestore_ReturnsMessageOnlyWhenSomethingHappened(RestoreStatus status, string? fragment)
    {
        var message = SecurityService.DescribeRestore(new RestoreOutcome(status, "r.zip", "C:/copia", "detalle"));

        if (fragment is null)
        {
            Assert.Null(message);
            return;
        }

        Assert.Contains(fragment, message);
        Assert.Contains("C:/copia", message);
    }

    [Fact]
    public void DescribeLastBackup_ShowsDateAndLastError()
    {
        Assert.Contains("Todavía no", SecurityPanel.DescribeLastBackup(new BackupSettings()));
        var text = SecurityPanel.DescribeLastBackup(new BackupSettings(
            LastBackupAtUtc: new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero),
            LastError: "disco desconectado"));
        Assert.Contains("Último respaldo", text);
        Assert.Contains("disco desconectado", text);
    }

    [Theory]
    [InlineData(500, "500 B")]
    [InlineData(2048, "2 KB")]
    [InlineData(3 * 1024 * 1024, "3 MB")]
    public void FormatSize_UsesReadableUnits(long size, string expected) =>
        Assert.Equal(expected, BackupRow.FormatSize(size));

    [Fact]
    public async Task BackupScheduler_RunsAndReportsInvalidOrFailedBackups()
    {
        var errors = new List<Exception>();
        var info = new BackupInfo("r.zip", DateTimeOffset.UtcNow, 1, 0, "AA");
        var results = new Queue<Func<BackupResult?>>();
        results.Enqueue(() => null);
        results.Enqueue(() => new BackupResult(info, new BackupVerification(false, true, "mal"), 0));
        results.Enqueue(() => throw new IOException("sin disco"));
        var scheduler = new BackupScheduler(_ => Task.FromResult(results.Dequeue()()), on_error: errors.Add);

        await scheduler.RunOnceAsync();
        await scheduler.RunOnceAsync();
        await scheduler.RunOnceAsync();

        Assert.NotNull(scheduler.LastResult);
        Assert.Equal(2, errors.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackupScheduler(_ => Task.FromResult<BackupResult?>(null), TimeSpan.Zero));
    }

    [Fact]
    public async Task BackupScheduler_StartAndStop_RunsFirstPass()
    {
        var calls = 0;
        var first_pass = new TaskCompletionSource();
        await using var scheduler = new BackupScheduler(_ =>
        {
            calls++;
            first_pass.TrySetResult();
            return Task.FromResult<BackupResult?>(null);
        });

        scheduler.Start();
        scheduler.Start();
        await first_pass.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(scheduler.IsRunning);
        await scheduler.StopAsync();

        Assert.False(scheduler.IsRunning);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task SecurityPanel_BackupVerifyAndRestore_UseTheBackupService()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var security = new SecurityService(context.Database);
        var dialogs = new FakeDialogService();
        dialogs.Confirmations.Enqueue(true);
        dialogs.Confirmations.Enqueue(false);
        var external = Path.Combine(context.DataDirectory, "externo");

        RunOnStaWithDispatcher(async () =>
        {
            var panel = new SecurityPanel(security, dialogs, () => null, () => { }, _ => external);
            panel.Refresh();
            Assert.Equal(System.Windows.Visibility.Visible, ((TextBlock)panel.FindName("EmptyBackupsText")).Visibility);

            SecurityPanelTests.Click(panel, "ChangeFolderButton");
            SecurityPanelTests.Click(panel, "AutomaticBox");
            await panel.BackupNowAsync();
            var list = (ListBox)panel.FindName("BackupsList");
            Assert.Single(list.Items);

            await panel.VerifySelectedAsync();
            Assert.Contains("Respaldo correcto", ((TextBlock)panel.FindName("MessageText")).Text);

            await panel.RestoreSelectedAsync();
            Assert.True(security.Backups.IsRestorePending);
            Assert.Contains("próxima vez", ((TextBlock)panel.FindName("MessageText")).Text);

            SecurityPanelTests.Click(panel, "CancelRestoreButton");
            Assert.False(security.Backups.IsRestorePending);
        });

        Assert.Equal(external, security.Backups.DestinationDirectory);
    }

    [Fact]
    public async Task SecurityPanel_RestoreOfBackupWithOtherKey_AsksForRecoveryKey()
    {
        await using var source = await DesktopTestContext.CreateAsync();
        var source_security = new SecurityService(source.Database);
        var backup = (await source_security.Backups.CreateBackupAsync()).Backup;
        await using var context = await DesktopTestContext.CreateAsync();
        var security = new SecurityService(context.Database);
        security.Backups.SaveSettings(Path.GetDirectoryName(backup.Path), is_automatic: true);
        var dialogs = new FakeDialogService();
        dialogs.Confirmations.Enqueue(true);
        dialogs.TextPrompts.Enqueue(null);
        var restarted = false;

        RunOnStaWithDispatcher(async () =>
        {
            var panel = new SecurityPanel(security, dialogs, () => null, () => restarted = true);
            panel.Refresh();
            await panel.RestoreSelectedAsync();
        });

        Assert.Single(dialogs.TextPromptRequests);
        Assert.False(security.Backups.IsRestorePending);
        Assert.False(restarted);
    }

    /// <summary>
    /// Ejecuta código asíncrono de la vista en un hilo STA con despachador,
    /// para que las continuaciones vuelvan al hilo de la interfaz.
    /// </summary>
    internal static void RunOnStaWithDispatcher(Func<Task> action)
    {
        SecurityPanelTests.RunOnSta(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var task = action();
            var frame = new DispatcherFrame();
            var dispatcher = Dispatcher.CurrentDispatcher;
            task.ContinueWith(_ => dispatcher.BeginInvoke(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
        });
    }
}
