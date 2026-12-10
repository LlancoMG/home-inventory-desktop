using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.Views;
using HomeInventory.Infrastructure.Security;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class SecurityPanelTests
{
    [Fact]
    public async Task ExportRecoveryKey_WritesCurrentKeyToChosenFile()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var security = new SecurityService(context.Database);
        var export_path = Path.Combine(context.DataDirectory, "clave.txt");

        security.ExportRecoveryKey(export_path);

        var expected_key = new MasterKeyManager(context.DataDirectory).ExportRecoveryKey();
        Assert.Contains(expected_key, File.ReadAllText(export_path));
    }

    [Fact]
    public async Task RequestAndCancelKeyRotation_UpdatesPendingState()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var security = new SecurityService(context.Database);

        security.RequestKeyRotation();
        var pending_after_request = security.IsKeyRotationPending;
        security.CancelKeyRotation();

        Assert.True(pending_after_request);
        Assert.False(security.IsKeyRotationPending);
    }

    [Fact]
    public async Task InitializeAsync_PendingRotation_ReopensDataWithNewKey()
    {
        var data_directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        var first = await Data.InventoryDatabase.InitializeAsync(data_directory, seed_demo_data: false);
        var old_key = new MasterKeyManager(data_directory).GetOrCreateMasterKey();
        first.ClearPool();
        new SecurityService(first).RequestKeyRotation();

        var second = await Data.InventoryDatabase.InitializeAsync(data_directory, seed_demo_data: false);
        try
        {
            await using var db_context = second.CreateContext();
            Assert.Equal(KeyRotationStatus.Rotated, second.KeyRotation.Status);
            Assert.NotEqual(old_key, new MasterKeyManager(data_directory).GetOrCreateMasterKey());
            Assert.Single(db_context.Households);
        }
        finally
        {
            second.ClearPool();
            Directory.Delete(data_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(KeyRotationStatus.NotRequested, false, null)]
    [InlineData(KeyRotationStatus.Rotated, true, "Exporta la nueva clave")]
    [InlineData(KeyRotationStatus.RolledBack, true, "se volvió a la anterior")]
    public void DescribeKeyRotation_ReturnsMessageOnlyWhenSomethingHappened(
        KeyRotationStatus status,
        bool has_message,
        string? expected_fragment)
    {
        var message = SecurityService.DescribeKeyRotation(
            new KeyRotationOutcome(status, 3, 1, "detalle"));

        Assert.Equal(has_message, message is not null);
        if (expected_fragment is not null)
        {
            Assert.Contains(expected_fragment, message);
        }
    }

    [Fact]
    public void ParsePreviousProcessId_ReadsOnlyTheRestartArgument()
    {
        Assert.Equal(42, AppRestart.ParsePreviousProcessId([AppRestart.wait_for_process_argument, "42"]));
        Assert.Null(AppRestart.ParsePreviousProcessId([]));
        Assert.Null(AppRestart.ParsePreviousProcessId([AppRestart.wait_for_process_argument, "x"]));
        Assert.Null(AppRestart.ParsePreviousProcessId(["42"]));
    }

    [Fact]
    public async Task WaitForPreviousInstanceAsync_FinishedProcess_ReturnsImmediately()
    {
        await AppRestart.WaitForPreviousInstanceAsync([AppRestart.wait_for_process_argument, int.MaxValue.ToString()]);
        await AppRestart.WaitForPreviousInstanceAsync([]);
    }

    [Fact]
    public async Task SecurityPanel_RotateExportAndCancel_UseTheSecurityService()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var security = new SecurityService(context.Database);
        var dialogs = new FakeDialogService();
        dialogs.Confirmations.Enqueue(true);
        dialogs.Confirmations.Enqueue(true);
        var export_path = Path.Combine(context.DataDirectory, "exportada.txt");
        var restart_count = 0;

        RunOnSta(() =>
        {
            var panel = new SecurityPanel(security, dialogs, () => export_path, () => restart_count++);
            var closed = false;
            panel.CloseRequested += (_, _) => closed = true;

            Click(panel, "ExportKeyButton");
            Click(panel, "RotateKeyButton");

            Assert.True(File.Exists(export_path));
            Assert.True(security.IsKeyRotationPending);
            Assert.True(closed);
            Assert.Equal(1, restart_count);
            Assert.False(((Button)panel.FindName("RotateKeyButton")).IsEnabled);

            Click(panel, "CancelRotationButton");
            Assert.False(security.IsKeyRotationPending);
            Assert.True(((Button)panel.FindName("RotateKeyButton")).IsEnabled);
        });
    }

    [Fact]
    public async Task SecurityPanel_DeclinedRotation_DoesNotRequestIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var security = new SecurityService(context.Database);
        var dialogs = new FakeDialogService();
        dialogs.Confirmations.Enqueue(false);

        RunOnSta(() =>
        {
            var panel = new SecurityPanel(security, dialogs, () => null, () => { });
            Click(panel, "ExportKeyButton");
            Click(panel, "RotateKeyButton");

            Assert.False(security.IsKeyRotationPending);
        });
    }

    internal static void Click(FrameworkElement panel, string button_name)
    {
        var button = (System.Windows.Controls.Primitives.ButtonBase)panel.FindName(button_name);
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    internal static void RunOnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureApplicationResources();
                action();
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

    // WPF admite una sola Application por proceso: se reutiliza y no se cierra.
    private static void EnsureApplicationResources()
    {
        var application = System.Windows.Application.Current ?? new System.Windows.Application();
        if (application.Resources.MergedDictionaries.Count > 0)
        {
            return;
        }

        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/HomeInventory.Desktop;component/Themes/Dark.xaml")
        });
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/HomeInventory.Desktop;component/Themes/BaseStyles.xaml")
        });
        application.Resources["BoolToVisibility"] = new BooleanToVisibilityConverter();
        application.Resources["InverseBoolToVisibility"] = new Converters.InverseBooleanToVisibilityConverter();
    }
}
