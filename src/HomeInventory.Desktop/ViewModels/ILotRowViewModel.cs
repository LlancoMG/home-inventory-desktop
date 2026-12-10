namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Fila de lote en las listas del detalle (por artículo o por espacio). Permite
/// que las acciones de quitar unidades o eliminar el lote sirvan para ambas.
/// </summary>
public interface ILotRowViewModel
{
    Guid LotId { get; }

    decimal Quantity { get; }

    /// <summary>Texto para confirmaciones, por ejemplo «el lote de «Arroz» (sin vencimiento)».</summary>
    string Description { get; }
}
