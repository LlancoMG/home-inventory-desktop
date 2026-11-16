using System.Windows;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Items;
using UserThemeMode = HomeInventory.Domain.Users.ThemeMode;

namespace HomeInventory.Desktop.Views;

public partial class PreferencesWindow : Window
{
    private readonly IInventoryService _inventory_service;
    private readonly IThemeService _theme_service;

    public PreferencesWindow(IInventoryService inventory_service, IThemeService theme_service)
    {
        _inventory_service = inventory_service ?? throw new ArgumentNullException(nameof(inventory_service));
        _theme_service = theme_service ?? throw new ArgumentNullException(nameof(theme_service));
        InitializeComponent();

        ThemeBox.ItemsSource = Enum.GetValues<UserThemeMode>()
            .Select(theme => new ThemeOption(theme, DisplayText.ForTheme(theme)))
            .ToList();
        LanguageBox.ItemsSource = new List<LanguageOption>
        {
            new("es", "Español (es)")
        };
        UnitBox.ItemsSource = Enum.GetValues<UnitOfMeasure>()
            .Select(unit => new UnitOption(unit, DisplayText.ForUnit(unit)))
            .ToList();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var result = await _inventory_service.GetPreferencesAsync();
        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
            return;
        }

        var preferences = result.Value!;
        ThemeBox.SelectedValue = preferences.Theme;
        LanguageBox.SelectedValue = preferences.Language;
        UnitBox.SelectedValue = preferences.DefaultUnit;
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        if (ThemeBox.SelectedValue is not UserThemeMode theme)
        {
            ShowError("Selecciona un tema.");
            return;
        }

        if (LanguageBox.SelectedValue is not string language)
        {
            ShowError("Selecciona un idioma.");
            return;
        }

        if (UnitBox.SelectedValue is not UnitOfMeasure unit)
        {
            ShowError("Selecciona una unidad por defecto.");
            return;
        }

        SetBusy(true);
        var result = await _inventory_service.UpdatePreferencesAsync(
            new UpdatePreferencesCommand(theme, language, unit));
        SetBusy(false);

        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
            return;
        }

        _theme_service.Apply(theme == UserThemeMode.Dark);
        DialogResult = true;
    }

    private void SetBusy(bool is_busy)
    {
        ThemeBox.IsEnabled = !is_busy;
        LanguageBox.IsEnabled = !is_busy;
        UnitBox.IsEnabled = !is_busy;
        SaveButton.IsEnabled = !is_busy;
        CancelButton.IsEnabled = !is_busy;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}

public sealed record ThemeOption(UserThemeMode Value, string Label);

public sealed record LanguageOption(string Value, string Label);
