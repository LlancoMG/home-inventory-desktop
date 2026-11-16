using System.Windows;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Artículo que se arrastra desde el buscador o la lista de contenido hacia un
/// espacio del plano.
/// </summary>
public sealed record PlanItemDragData(Guid ItemId, string ItemName)
{
    /// <summary>Formato propio para no confundirlo con un arrastre de archivos.</summary>
    public const string Format = "HomeInventory.PlanItem";

    public static bool TryGet(IDataObject data, out PlanItemDragData payload)
    {
        if (data.GetDataPresent(Format) && data.GetData(Format) is PlanItemDragData item)
        {
            payload = item;
            return true;
        }

        payload = null!;
        return false;
    }
}
