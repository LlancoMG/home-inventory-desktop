using System.Windows;

namespace HomeInventory.Desktop.Services;

public sealed class ThemeService : IThemeService
{
    private const string dark_theme_uri = "pack://application:,,,/HomeInventory.Desktop;component/Themes/Dark.xaml";
    private const string light_theme_uri = "pack://application:,,,/HomeInventory.Desktop;component/Themes/Light.xaml";

    public bool IsDark { get; private set; } = true;

    public void Toggle() => Apply(!IsDark);

    public void Apply(bool is_dark)
    {
        var application = System.Windows.Application.Current;
        if (application is null)
        {
            return;
        }

        var dictionaries = application.Resources.MergedDictionaries;
        var theme_dictionary = dictionaries.FirstOrDefault(dictionary =>
            dictionary.Source?.OriginalString.Contains("Themes/Dark.xaml", StringComparison.OrdinalIgnoreCase) == true
            || dictionary.Source?.OriginalString.Contains("Themes/Light.xaml", StringComparison.OrdinalIgnoreCase) == true);

        var replacement = new ResourceDictionary
        {
            Source = new Uri(is_dark ? dark_theme_uri : light_theme_uri, UriKind.Absolute)
        };

        if (theme_dictionary is null)
        {
            dictionaries.Add(replacement);
        }
        else
        {
            var index = dictionaries.IndexOf(theme_dictionary);
            dictionaries[index] = replacement;
        }

        IsDark = is_dark;
    }
}
