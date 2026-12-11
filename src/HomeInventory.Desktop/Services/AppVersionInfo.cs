using System.Reflection;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Versión instalada (T-12.04). <c>tools/publish-release.ps1</c> la fija con
/// <c>-p:Version</c> y es la misma que lleva el paquete de Velopack.
/// </summary>
public static class AppVersionInfo
{
    public static string Current { get; } = Describe(typeof(AppVersionInfo).Assembly);

    public static string Label => $"Inventario del Hogar, versión {Current}";

    /// <summary>Versión informativa sin el sufijo «+commit» que agrega el SDK.</summary>
    public static string Describe(Assembly assembly)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var metadata_start = informational.IndexOf('+', StringComparison.Ordinal);
            return metadata_start > 0 ? informational[..metadata_start] : informational;
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
