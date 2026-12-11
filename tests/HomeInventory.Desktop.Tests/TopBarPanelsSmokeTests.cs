using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using HomeInventory.Desktop.ViewModels;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Paneles desplegables de la barra superior: su XAML real se carga con los
/// dos temas y sus datos, para detectar recursos o plantillas inválidas que
/// solo fallarían al abrir el panel en la app.
/// </summary>
public sealed partial class TopBarPanelsSmokeTests
{
    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public async Task LoansAndNotificationsPanels_LoadWithTheThemeAndTheirData(string theme_name)
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateItemAsync(room_id, "Taladro", quantity: 2);
        await context.CreateNotificationAsync("Leche por vencer");
        var loans = new LoansViewModel(context.Service, context.Clock);
        await loans.InitializeAsync();
        loans.IsLendFormOpen = true;
        loans.IsNewContactOpen = true;
        var notifications = new NotificationsViewModel(context.Service, context.Clock);
        await notifications.InitializeAsync();

        RenderOnStaThread(theme_name, ("LoansPanel.xaml", loans), ("NotificationsPanel.xaml", notifications));
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void AccountAndPreferencesPanels_LoadWithTheTheme(string theme_name) =>
        RenderOnStaThread(theme_name, ("AccountPanel.xaml", null), ("PreferencesPanel.xaml", null));

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void SecurityPanel_LoadsWithTheTheme(string theme_name) =>
        RenderOnStaThread(theme_name, ("SecurityPanel.xaml", null));

    /// <summary>
    /// Carga cada panel desde su XAML sin la clase de código, con sus recursos:
    /// los temas y los convertidores de App.xaml, y lo mide.
    /// </summary>
    internal static void RenderOnStaThread(string theme_name, params (string FileName, object? DataContext)[] panels)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                foreach (var (file_name, data_context) in panels)
                {
                    var panel = LoadPanel(file_name, theme_name);
                    panel.DataContext = data_context;
                    // Se mide sin mostrar ventana: otra prueba cierra la Application
                    // compartida y desde entonces Window.Show() no crea la ventana.
                    panel.Measure(new Size(560, 900));
                    panel.Arrange(new Rect(0, 0, 560, 900));
                    panel.UpdateLayout();
                    Assert.True(panel.ActualHeight > 0, $"{file_name} no se dibujó.");
                }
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

    // Los temas y convertidores de App.xaml se insertan como recursos del
    // propio panel, para que los StaticResource se resuelvan igual que en la app.
    private static FrameworkElement LoadPanel(string file_name, string theme_name)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        var path = Path.Combine(FindRepositoryRoot(), "src", "HomeInventory.Desktop", "Views", file_name);
        var markup = File.ReadAllText(path);
        markup = ClassAttributePattern().Replace(markup, string.Empty);
        markup = EventAttributePattern().Replace(markup, string.Empty);
        // T-12.03: sin x:Class el lector no conoce el ensamblado local de {res:Text}.
        markup = markup.Replace(
            "clr-namespace:HomeInventory.Desktop.Resources\"",
            "clr-namespace:HomeInventory.Desktop.Resources;assembly=HomeInventory.Desktop\"",
            StringComparison.Ordinal);
        var resources =
            "<UserControl.Resources><ResourceDictionary>" +
            "<ResourceDictionary.MergedDictionaries>" +
            $"<ResourceDictionary Source=\"pack://application:,,,/HomeInventory.Desktop;component/Themes/{theme_name}.xaml\" />" +
            "<ResourceDictionary Source=\"pack://application:,,,/HomeInventory.Desktop;component/Themes/BaseStyles.xaml\" />" +
            "</ResourceDictionary.MergedDictionaries>" +
            "<BooleanToVisibilityConverter x:Key=\"BoolToVisibility\" />" +
            "<smoke_converters:InverseBooleanToVisibilityConverter x:Key=\"InverseBoolToVisibility\" " +
            "xmlns:smoke_converters=\"clr-namespace:HomeInventory.Desktop.Converters;assembly=HomeInventory.Desktop\" />" +
            "</ResourceDictionary></UserControl.Resources>";
        var root_end = markup.IndexOf('>', markup.IndexOf("<UserControl", StringComparison.Ordinal));
        markup = markup.Insert(root_end + 1, resources);
        return (FrameworkElement)XamlReader.Parse(markup);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HomeInventory.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("No se encontró HomeInventory.sln.");
    }

    [GeneratedRegex(@"\sx:Class=""[^""]*""")]
    private static partial Regex ClassAttributePattern();

    [GeneratedRegex(@"\s(Loaded|Unloaded|Click|MouseDown)=""[^""]*""")]
    private static partial Regex EventAttributePattern();
}
