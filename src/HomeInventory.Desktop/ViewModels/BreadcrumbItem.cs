namespace HomeInventory.Desktop.ViewModels;

/// <summary>Un nivel de la ruta de navegación del plano.</summary>
public sealed record BreadcrumbItem(Guid Id, string Name, bool IsCurrent = false);
