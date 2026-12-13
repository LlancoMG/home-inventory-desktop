using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Items;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;

namespace HomeInventory.Desktop.Views;

public partial class ItemEditorWindow : Window
{
    private readonly ItemEditorContext _context;
    private IReadOnlyDictionary<string, string> _existing_extra_data;
    private CategoryDto? _shown_category;
    private readonly Dictionary<string, Func<string?>> _dynamic_field_readers = new(StringComparer.OrdinalIgnoreCase);

    public ItemEditorWindow(ItemEditorContext context)
    {
        InitializeComponent();
        _context = context;
        _existing_extra_data = context.IsEdit && context.ExistingItem is not null
            ? context.ExistingItem.Item.ExtraData
            : new Dictionary<string, string>();
        Loaded += OnLoaded;
    }

    public ItemEditorResult? Result { get; private set; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        HeaderText.Text = _context.IsEdit ? "Editar artículo" : "Nuevo artículo";
        SubtitleText.Text = _context.IsEdit
            ? "Actualiza los datos del artículo. Si cambias la categoría se conservan los campos en común y los demás se quitan."
            : "Completa los datos y el primer lote de stock.";

        CategoryCombo.ItemsSource = _context.Categories;
        SpaceCombo.ItemsSource = _context.Spaces;
        UnitCombo.ItemsSource = Enum.GetValues<UnitOfMeasure>()
            .Select(unit => new UnitOption(unit, DisplayText.ForUnit(unit)))
            .ToList();

        SaveAndAddAnotherButton.Visibility = _context.IsEdit ? Visibility.Collapsed : Visibility.Visible;

        if (_context.IsEdit && _context.ExistingItem is not null)
        {
            var item = _context.ExistingItem.Item;
            HeaderText.Text = "Editar artículo";
            CategoryCombo.SelectedItem = _context.Categories.FirstOrDefault(category => category.Id == item.CategoryId);
            NameBox.Text = item.Name;
            DescriptionBox.Text = item.Description;
            UnitCombo.SelectedValue = item.Unit;
            MinimumStockBox.Text = item.MinimumStock.ToString(CultureInfo.CurrentCulture);
            BrandBox.Text = item.Brand ?? string.Empty;
            BarcodeBox.Text = item.Barcode ?? string.Empty;
            InitialStockPanel.Visibility = Visibility.Collapsed;

            var space_id = _context.ExistingItem.StockLots.FirstOrDefault()?.SpaceId ?? _context.DefaultSpaceId;
            SpaceCombo.SelectedItem = _context.Spaces.FirstOrDefault(space => space.Id == space_id)
                ?? _context.Spaces.FirstOrDefault();
        }
        else
        {
            // Recuerda la última categoría usada para cargar varios seguidos (T-12.11).
            CategoryCombo.SelectedItem = _context.Categories.FirstOrDefault(category => category.Id == _context.DefaultCategoryId)
                ?? _context.Categories.FirstOrDefault();
            UnitCombo.SelectedValue = _context.DefaultUnit;
            SpaceCombo.SelectedItem = _context.Spaces.FirstOrDefault(space => space.Id == _context.DefaultSpaceId)
                ?? _context.Spaces.FirstOrDefault();
        }

        NameBox.Focus();
    }

    private void OnCategoryChanged(object sender, SelectionChangedEventArgs e)
    {
        var next_category = CategoryCombo.SelectedItem as CategoryDto;
        if (_shown_category is not null && next_category is not null && _shown_category.Id != next_category.Id)
        {
            // Lo escrito en los campos en común pasa a la nueva categoría (T-12.11).
            var typed_values = _dynamic_field_readers
                .Select(pair => (pair.Key, Value: pair.Value()))
                .Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
                .ToDictionary(pair => pair.Key, pair => pair.Value!, StringComparer.OrdinalIgnoreCase);
            _existing_extra_data = ItemExtraDataBuilder.CarryOver(_shown_category.Fields, typed_values, next_category.Fields);
        }

        _shown_category = next_category;
        _dynamic_field_readers.Clear();
        DynamicFieldsPanel.Children.Clear();

        if (CategoryCombo.SelectedItem is not CategoryDto category || category.Fields.Count == 0)
        {
            DynamicFieldsSection.Visibility = Visibility.Collapsed;
            return;
        }

        DynamicFieldsSection.Visibility = Visibility.Visible;

        foreach (var field in category.Fields.OrderBy(field => field.SortOrder).ThenBy(field => field.Label))
        {
            var field_panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            field_panel.Children.Add(new TextBlock
            {
                Text = field.IsRequired ? $"{field.Label.ToUpperInvariant()} *" : field.Label.ToUpperInvariant(),
                Style = (Style)FindResource("SectionTitle"),
                Margin = new Thickness(0, 0, 0, 4)
            });
            field_panel.Children.Add(CreateFieldControl(field));
            DynamicFieldsPanel.Children.Add(field_panel);
        }
    }

    private FrameworkElement CreateFieldControl(CategoryFieldDto field)
    {
        _existing_extra_data.TryGetValue(field.Key, out var current_value);

        switch (field.DataType)
        {
            case CategoryFieldDataType.Text:
                {
                    var text_box = new TextBox { Text = current_value ?? string.Empty };
                    _dynamic_field_readers[field.Key] = () => text_box.Text;
                    return text_box;
                }

            case CategoryFieldDataType.Number:
                {
                    var text_box = new TextBox
                    {
                        Text = current_value ?? string.Empty,
                        ToolTip = "Escribe un número, por ejemplo 12,5."
                    };
                    _dynamic_field_readers[field.Key] = () => text_box.Text;
                    return text_box;
                }

            case CategoryFieldDataType.Date:
                {
                    var date_picker = new DatePicker();
                    if (TryParseDate(current_value, out var date))
                    {
                        date_picker.SelectedDate = date.ToDateTime(TimeOnly.MinValue);
                    }

                    _dynamic_field_readers[field.Key] = () => date_picker.SelectedDate is DateTime selected_date
                        ? selected_date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                        : null;
                    return date_picker;
                }

            case CategoryFieldDataType.Boolean:
                {
                    var check_box = new CheckBox
                    {
                        Content = "Sí",
                        IsThreeState = !field.IsRequired,
                        IsChecked = ParseBoolean(current_value) ?? (field.IsRequired ? false : null)
                    };
                    _dynamic_field_readers[field.Key] = () => check_box.IsChecked switch
                    {
                        true => "true",
                        false => "false",
                        _ => null
                    };
                    return check_box;
                }

            case CategoryFieldDataType.Choice:
                {
                    var combo_box = new ComboBox
                    {
                        ItemsSource = field.Options,
                        SelectedItem = field.Options.FirstOrDefault(option =>
                            string.Equals(option, current_value, StringComparison.OrdinalIgnoreCase))
                    };
                    _dynamic_field_readers[field.Key] = () => combo_box.SelectedItem as string;
                    return combo_box;
                }

            default:
                {
                    var text_box = new TextBox { Text = current_value ?? string.Empty };
                    _dynamic_field_readers[field.Key] = () => text_box.Text;
                    return text_box;
                }
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => Save(add_another: false);

    private void OnSaveAndAddAnotherClick(object sender, RoutedEventArgs e) => Save(add_another: true);

    /// <summary>Sugiere artículos existentes con un nombre parecido mientras se escribe.</summary>
    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        if (_context.IsEdit || _context.KnownItems is not { Count: > 0 } known_items)
        {
            return;
        }

        var matches = ItemNameSuggestions.Find(known_items, NameBox.Text);
        SuggestionsList.SelectionChanged -= OnSuggestionPicked;
        SuggestionsList.ItemsSource = matches.Similar;
        SuggestionsList.SelectedItem = null;
        SuggestionsList.SelectionChanged += OnSuggestionPicked;
        SuggestionsBorder.Visibility = matches.Similar.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ExistingHint.Text = matches.Exact is { } exact
            ? $"«{exact.Name}» ya existe en {exact.LocationPath}. Al guardar podrás sumar la cantidad al existente."
            : string.Empty;
        ExistingHint.Visibility = matches.Exact is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnSuggestionPicked(object sender, SelectionChangedEventArgs e)
    {
        if (SuggestionsList.SelectedItem is not ItemListRowDto picked)
        {
            return;
        }

        NameBox.Text = picked.Name;
        NameBox.CaretIndex = NameBox.Text.Length;
        CategoryCombo.SelectedItem = _context.Categories.FirstOrDefault(category => category.Id == picked.CategoryId)
            ?? CategoryCombo.SelectedItem;
        UnitCombo.SelectedValue = picked.Unit;
        SuggestionsBorder.Visibility = Visibility.Collapsed;
        QuantityBox.Focus();
    }

    private void Save(bool add_another)
    {
        if (CategoryCombo.SelectedItem is not CategoryDto category)
        {
            ShowValidation("Selecciona una categoría.");
            return;
        }

        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ShowValidation("El nombre del artículo es obligatorio.");
            return;
        }

        if (SpaceCombo.SelectedItem is not SpaceOption space)
        {
            ShowValidation("Selecciona un espacio para guardar el artículo.");
            return;
        }

        if (!TryParseDecimal(MinimumStockBox.Text, out var minimum_stock) || minimum_stock < 0)
        {
            ShowValidation("El stock mínimo debe ser un número mayor o igual a cero.");
            return;
        }

        var quantity = 1m;
        if (!_context.IsEdit
            && (!TryParseDecimal(QuantityBox.Text, out quantity) || quantity <= 0))
        {
            ShowValidation("La cantidad inicial debe ser un número mayor que cero.");
            return;
        }

        var unit = UnitCombo.SelectedValue is UnitOfMeasure selected_unit
            ? selected_unit
            : UnitOfMeasure.Unit;

        var expiry_date = !_context.IsEdit && ExpiryPicker.SelectedDate is DateTime expiry
            ? DateOnly.FromDateTime(expiry)
            : (DateOnly?)null;

        var raw_values = _dynamic_field_readers.ToDictionary(
            pair => pair.Key,
            pair => pair.Value(),
            StringComparer.OrdinalIgnoreCase);

        if (!ItemExtraDataBuilder.TryBuild(category.Fields, raw_values, out var extra_data, out var extra_error))
        {
            ShowValidation(extra_error ?? "Revisa los campos de la categoría.");
            return;
        }

        Result = new ItemEditorResult(
            category.Id,
            NameBox.Text.Trim(),
            DescriptionBox.Text.Trim(),
            unit,
            minimum_stock,
            space.Id,
            quantity,
            expiry_date,
            NullIfEmpty(BrandBox.Text),
            NullIfEmpty(BarcodeBox.Text),
            extra_data,
            add_another);

        DialogResult = true;
    }

    private void ShowValidation(string message) =>
        MessageBox.Show(this, message, "Datos incompletos", MessageBoxButton.OK, MessageBoxImage.Warning);

    private static bool TryParseDecimal(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value)
        || decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);

    private static bool TryParseDate(string? text, out DateOnly date) =>
        DateOnly.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out date)
        || DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool? ParseBoolean(string? text) =>
        bool.TryParse(text, out var value) ? value : null;

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
