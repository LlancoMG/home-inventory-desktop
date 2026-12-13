namespace HomeInventory.Desktop.Services;

public interface IThemeService
{
    bool IsDark { get; }

    void Toggle();

    void Apply(bool is_dark);
}
