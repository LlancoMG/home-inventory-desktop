using HomeInventory.Desktop.Mvvm;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Capas del plano 2D que se pueden mostrar u ocultar (T-12.12), como en los
/// planificadores de planos. Ocultar una capa solo cambia el dibujo: los datos
/// siguen en el detalle, la tabla y la ayuda emergente de cada espacio.
/// </summary>
public sealed class PlanLayerOptions : ObservableObject
{
    private bool _show_names = true;
    private bool _show_dimensions;
    private bool _show_area = true;
    private bool _show_badges = true;
    private bool _show_grid = true;

    /// <summary>Se avisa al cambiar una capa que necesita datos nuevos (insignias).</summary>
    public event EventHandler? BadgesEnabled;

    public bool ShowNames
    {
        get => _show_names;
        set => SetProperty(ref _show_names, value);
    }

    /// <summary>Ancho × largo en centímetros sobre cada espacio.</summary>
    public bool ShowDimensions
    {
        get => _show_dimensions;
        set => SetProperty(ref _show_dimensions, value);
    }

    /// <summary>Superficie en m² de cada habitación.</summary>
    public bool ShowArea
    {
        get => _show_area;
        set => SetProperty(ref _show_area, value);
    }

    /// <summary>Cantidad de artículos y aviso de vencidos o faltantes.</summary>
    public bool ShowBadges
    {
        get => _show_badges;
        set
        {
            if (SetProperty(ref _show_badges, value) && value)
            {
                BadgesEnabled?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool ShowGrid
    {
        get => _show_grid;
        set => SetProperty(ref _show_grid, value);
    }
}
