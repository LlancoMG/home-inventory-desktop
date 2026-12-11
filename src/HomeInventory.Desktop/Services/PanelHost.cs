using System.Windows;
using System.Windows.Media;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Contenedor de los paneles desplegables de la barra superior (préstamos,
/// notificaciones, configuración y cuenta). Lo implementa la ventana
/// principal: los paneles se abren sobre ella en lugar de en otra ventana.
/// </summary>
public interface IPanelHost
{
    /// <summary>Clave del panel abierto, o <c>null</c> si no hay ninguno.</summary>
    string? OpenPanelKey { get; }

    /// <summary>
    /// Muestra el panel (cerrando el que hubiera) y termina cuando se cierra.
    /// </summary>
    Task ShowPanelAsync(PanelRequest request);

    /// <summary>Cierra el panel abierto, si hay uno.</summary>
    void ClosePanel();
}

/// <summary>Contenido de un panel que puede pedir cerrarse (por ejemplo, al guardar).</summary>
public interface IPanelContent
{
    event EventHandler? CloseRequested;
}

/// <param name="Key">Identifica el panel para que su botón lo abra o lo cierre.</param>
/// <param name="FullHeight">Ocupa todo el alto disponible en lugar de ajustarse al contenido.</param>
public sealed record PanelRequest(
    string Key,
    string Title,
    Geometry? Icon,
    FrameworkElement Content,
    double Width,
    bool FullHeight = false);

/// <summary>Claves de los paneles de la barra superior.</summary>
public static class PanelKeys
{
    public const string loans = "loans";
    public const string notifications = "notifications";
    public const string preferences = "preferences";
    public const string account = "account";
    public const string security = "security";
    public const string audit = "audit";
    public const string items = "items";
}
