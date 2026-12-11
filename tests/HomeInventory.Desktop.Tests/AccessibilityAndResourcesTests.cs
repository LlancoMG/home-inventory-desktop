using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HomeInventory.Desktop.Resources;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// T-12.03: los textos de las vistas salen de <c>Resources/Strings.resx</c>,
/// los controles de entrada tienen nombre accesible y los colores de texto de
/// ambos temas cumplen el contraste WCAG AA (4,5:1).
/// </summary>
public sealed partial class AccessibilityAndResourcesTests
{
    private const double minimum_text_contrast = 4.5;

    [Fact]
    public void UiText_ReturnsSpanishTextForKnownKey()
    {
        Assert.Equal("Cancelar", UiText.Get("ConfirmWindow_Cancelar", CultureInfo.InvariantCulture));
        Assert.True(UiText.Contains("ConfirmWindow_Cancelar"));
    }

    [Fact]
    public void UiText_MarksMissingKeyInsteadOfFailing()
    {
        Assert.Equal("[NoExiste_Clave]", UiText.Get("NoExiste_Clave"));
        Assert.False(UiText.Contains("NoExiste_Clave"));
        Assert.Throws<ArgumentException>(() => UiText.Get(" "));
    }

    [Fact]
    public void TextExtension_ProvidesResourceText()
    {
        Assert.Equal("Confirmar", new TextExtension("ConfirmWindow_Confirmar").ProvideValue(null!));
        Assert.Equal("Confirmar", new TextExtension { Key = "ConfirmWindow_Confirmar" }.ProvideValue(null!));
    }

    [Fact]
    public void EveryResourceKeyUsedByTheXaml_Exists()
    {
        var resource_keys = ReadResourceKeys();
        var missing = new List<string>();
        foreach (var (path, content) in ReadDesktopXaml())
        {
            foreach (Match match in ResourceKeyPattern().Matches(content))
            {
                if (!resource_keys.Contains(match.Groups[1].Value))
                {
                    missing.Add($"{Path.GetFileName(path)}: {match.Groups[1].Value}");
                }
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void EveryResourceKey_IsUsedAndHasText()
    {
        var used_keys = ReadDesktopXaml()
            .SelectMany(file => ResourceKeyPattern().Matches(file.Content).Select(match => match.Groups[1].Value))
            .ToHashSet();
        var document = XDocument.Load(ResourcePath());
        var unused_or_empty = document.Root!.Elements("data")
            .Where(data => !used_keys.Contains((string)data.Attribute("name")!)
                || string.IsNullOrWhiteSpace((string?)data.Element("value")))
            .Select(data => (string)data.Attribute("name")!)
            .ToList();

        Assert.Empty(unused_or_empty);
    }

    /// <summary>Ningún texto visible queda fijo en el XAML: todo pasa por <c>{res:Text …}</c>.</summary>
    [Fact]
    public void XamlHasNoHardCodedVisibleText()
    {
        var hard_coded = new List<string>();
        foreach (var (path, content) in ReadDesktopXaml())
        {
            foreach (Match match in VisibleTextAttributePattern().Matches(content))
            {
                var value = match.Groups[2].Value;
                if (!value.StartsWith('{') && value.Count(char.IsLetter) >= 2)
                {
                    hard_coded.Add($"{Path.GetFileName(path)}: {match.Groups[1].Value}=\"{value}\"");
                }
            }
        }

        Assert.Empty(hard_coded);
    }

    /// <summary>Los lectores de pantalla anuncian cada campo y cada lista por su nombre.</summary>
    [Fact]
    public void InputsAndListsHaveAccessibleName()
    {
        var unnamed = new List<string>();
        foreach (var (path, content) in ReadDesktopXaml())
        {
            foreach (Match match in InputControlPattern().Matches(content))
            {
                if (!match.Groups[2].Value.Contains("AutomationProperties.Name=", StringComparison.Ordinal)
                    && !match.Groups[2].Value.Contains("AutomationProperties.LabeledBy=", StringComparison.Ordinal))
                {
                    var line = content[..match.Index].Count(character => character == '\n') + 1;
                    unnamed.Add($"{Path.GetFileName(path)}:{line} {match.Groups[1].Value}");
                }
            }
        }

        Assert.Empty(unnamed);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void ThemeTextColors_MeetWcagAaContrast(string theme)
    {
        var colors = ReadThemeColors(theme);
        string[] foregrounds = ["Text", "Muted", "Accent", "Danger", "Success", "Warning"];
        string[] backgrounds = ["Window", "Panel", "Card", "Input", "Selected", "Hover", "AccentSoft"];
        var failures = new List<string>();
        foreach (var foreground in foregrounds)
        {
            foreach (var background in backgrounds)
            {
                AddIfLowContrast(failures, colors, foreground, background);
            }
        }

        AddIfLowContrast(failures, colors, "AccentText", "Accent");
        AddIfLowContrast(failures, colors, "DangerText", "Danger");

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData("000000", "FFFFFF", 21.0)]
    [InlineData("FFFFFF", "FFFFFF", 1.0)]
    [InlineData("767676", "FFFFFF", 4.54)]
    public void ContrastRatio_MatchesWcagFormula(string first, string second, double expected)
    {
        Assert.Equal(expected, ContrastRatio(first, second), 2);
    }

    private static void AddIfLowContrast(
        List<string> failures,
        IReadOnlyDictionary<string, string> colors,
        string foreground,
        string background)
    {
        var ratio = ContrastRatio(colors[foreground], colors[background]);
        if (ratio < minimum_text_contrast)
        {
            failures.Add($"{foreground} sobre {background}: {ratio:0.00}");
        }
    }

    internal static double ContrastRatio(string first_hex, string second_hex)
    {
        var first = RelativeLuminance(first_hex);
        var second = RelativeLuminance(second_hex);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double RelativeLuminance(string hex)
    {
        double Channel(int offset)
        {
            var value = Convert.ToInt32(hex.Substring(offset, 2), 16) / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(0)) + (0.7152 * Channel(2)) + (0.0722 * Channel(4));
    }

    private static Dictionary<string, string> ReadThemeColors(string theme)
    {
        var content = File.ReadAllText(Path.Combine(DesktopFolder(), "Themes", $"{theme}.xaml"));
        return ThemeBrushPattern().Matches(content)
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
    }

    private static HashSet<string> ReadResourceKeys() =>
        XDocument.Load(ResourcePath()).Root!.Elements("data")
            .Select(data => (string)data.Attribute("name")!)
            .ToHashSet();

    private static IEnumerable<(string Path, string Content)> ReadDesktopXaml()
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory.GetFiles(DesktopFolder(), "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{separator}obj{separator}") && !path.Contains($"{separator}bin{separator}"))
            .Select(path => (path, File.ReadAllText(path)))
            .ToList();
    }

    private static string ResourcePath() => Path.Combine(DesktopFolder(), "Resources", "Strings.resx");

    private static string DesktopFolder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HomeInventory.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(
            directory?.FullName ?? throw new DirectoryNotFoundException("No se encontró HomeInventory.sln."),
            "src",
            "HomeInventory.Desktop");
    }

    [GeneratedRegex(@"\{res:Text\s+(\w+)\s*\}")]
    private static partial Regex ResourceKeyPattern();

    [GeneratedRegex(@"\s(Text|Content|Header|ToolTip|Title|AutomationProperties\.Name|AutomationProperties\.HelpText)=""([^""]*)""")]
    private static partial Regex VisibleTextAttributePattern();

    // Solo etiquetas de control (no elementos de propiedad como <ListBox.ItemTemplate>).
    [GeneratedRegex(@"<(TextBox|PasswordBox|ComboBox|DatePicker|ListBox|ListView)(\s[^>]*?)?/?>", RegexOptions.Singleline)]
    private static partial Regex InputControlPattern();

    [GeneratedRegex(@"x:Key=""(\w+)Brush""\s+Color=""#([0-9A-Fa-f]{6})""")]
    private static partial Regex ThemeBrushPattern();
}
