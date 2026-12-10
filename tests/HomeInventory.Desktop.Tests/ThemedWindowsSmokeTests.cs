using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Pruebas de humo del sistema visual. Un recurso mal referenciado o una
/// plantilla inválida solo fallan en tiempo de ejecución, así que se cargan
/// los diccionarios reales y se aplica cada estilo a su control. No se crea
/// una <see cref="System.Windows.Application"/> porque WPF admite una sola por
/// proceso y otras pruebas ya la usan.
/// </summary>
public sealed partial class ThemedWindowsSmokeTests
{

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void EveryKeyedStyle_AppliesItsTemplateWithTheTheme(string theme_name)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var resources = LoadThemeResources(theme_name);
                var panel = new StackPanel();
                var window = new Window { Resources = resources, Content = panel };

                foreach (var key in resources.MergedDictionaries[1].Keys)
                {
                    if (resources[key] is not Style style
                        || style.TargetType.IsAbstract
                        || !typeof(Control).IsAssignableFrom(style.TargetType)
                        || typeof(ToolTip).IsAssignableFrom(style.TargetType)
                        || typeof(ContextMenu).IsAssignableFrom(style.TargetType)
                        || style.TargetType.GetConstructor(Type.EmptyTypes) is null)
                    {
                        continue;
                    }

                    var control = (Control)Activator.CreateInstance(style.TargetType)!;
                    control.Style = style;
                    panel.Children.Add(control);
                    Assert.True(control.ApplyTemplate() || control.Template is null);
                }

                panel.Measure(new Size(800, 600));
                panel.Arrange(new Rect(0, 0, 800, 600));
                window.Close();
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

    [Fact]
    public void ThemeDictionaries_DefineTheSameKeys()
    {
        var keys_by_theme = new Dictionary<string, HashSet<string>>();
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                foreach (var theme_name in new[] { "Dark", "Light" })
                {
                    var dictionary = LoadDictionary($"Themes/{theme_name}.xaml");
                    keys_by_theme[theme_name] = dictionary.Keys.Cast<object>().Select(key => key.ToString()!).ToHashSet();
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
        Assert.Equal(keys_by_theme["Dark"].Order(), keys_by_theme["Light"].Order());
    }

    [Fact]
    public void EveryStaticResourceUsedByTheDesktopXaml_IsDefined()
    {
        var desktop_folder = Path.Combine(FindRepositoryRoot(), "src", "HomeInventory.Desktop");
        var shared_keys = new HashSet<string>();
        foreach (var dictionary_path in Directory.GetFiles(Path.Combine(desktop_folder, "Themes"), "*.xaml")
            .Append(Path.Combine(desktop_folder, "App.xaml")))
        {
            shared_keys.UnionWith(ReadDefinedKeys(File.ReadAllText(dictionary_path)));
        }

        var missing = new List<string>();
        foreach (var xaml_path in Directory.GetFiles(desktop_folder, "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var content = File.ReadAllText(xaml_path);
            var local_keys = ReadDefinedKeys(content);
            foreach (Match match in StaticResourcePattern().Matches(content))
            {
                var key = match.Groups[1].Value;
                if (!shared_keys.Contains(key) && !local_keys.Contains(key))
                {
                    missing.Add($"{Path.GetFileName(xaml_path)}: {key}");
                }
            }
        }

        Assert.Empty(missing);
    }

    /// <summary>
    /// El relleno del campo debe aplicarse una sola vez: si la plantilla lo
    /// duplica, el texto empieza lejos del marcador de posición y queda
    /// recortado en altura (fallo visto en el buscador de la barra superior).
    /// </summary>
    [Fact]
    public void TextBox_AppliesItsPaddingOnce_AndKeepsTheTextVisible()
    {
        Exception? error = null;
        double text_left = double.NaN;
        double text_height = double.NaN;
        var thread = new Thread(() =>
        {
            try
            {
                var resources = LoadThemeResources("Dark");
                var text_box = new TextBox
                {
                    Height = 36,
                    Width = 300,
                    Padding = new Thickness(32, 6, 10, 6),
                    Text = "Leche",
                };
                var window = new Window { Resources = resources, Content = text_box };
                text_box.ApplyTemplate();
                text_box.Measure(new Size(300, 36));
                text_box.Arrange(new Rect(0, 0, 300, 36));
                text_box.UpdateLayout();

                var text_view = FindDescendantByTypeName(text_box, "TextBoxView")
                    ?? throw new InvalidOperationException("No se encontró la vista de texto.");
                text_left = text_view.TransformToAncestor(text_box).Transform(new Point(0, 0)).X;
                text_height = ((UIElement)text_view).RenderSize.Height;
                window.Close();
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
        // Borde (1) + relleno izquierdo (32) + margen interno del editor (~2).
        Assert.InRange(text_left, 32, 38);
        Assert.True(text_height >= 16, $"La vista de texto mide {text_height} px de alto.");
    }

    private static Visual? FindDescendantByTypeName(DependencyObject parent, string type_name)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child.GetType().Name == type_name && child is Visual visual)
            {
                return visual;
            }

            var found = FindDescendantByTypeName(child, type_name);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static ResourceDictionary LoadThemeResources(string theme_name)
    {
        var resources = new ResourceDictionary();
        resources.MergedDictionaries.Add(LoadDictionary($"Themes/{theme_name}.xaml"));
        resources.MergedDictionaries.Add(LoadDictionary("Themes/BaseStyles.xaml"));
        return resources;
    }

    /// <summary>
    /// Carga el BAML compilado con una URI de componente relativa, que no
    /// necesita el esquema pack:// registrado por una Application.
    /// </summary>
    private static ResourceDictionary LoadDictionary(string relative_path) =>
        (ResourceDictionary)System.Windows.Application.LoadComponent(
            new Uri($"/HomeInventory.Desktop;component/{relative_path}", UriKind.Relative));

    private static HashSet<string> ReadDefinedKeys(string xaml) =>
        DefinedKeyPattern().Matches(xaml).Select(match => match.Groups[1].Value).ToHashSet();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HomeInventory.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("No se encontró HomeInventory.sln.");
    }

    [GeneratedRegex(@"\{StaticResource\s+([A-Za-z_][\w]*)\s*\}")]
    private static partial Regex StaticResourcePattern();

    [GeneratedRegex(@"x:Key=""([^""{]+)""")]
    private static partial Regex DefinedKeyPattern();
}
