# 04 · Capa de aplicación

*Proyecto Inventario del Hogar · Documento 04 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

La capa de aplicación contiene los **casos de uso**: lo que el sistema hace, paso a paso, usando el dominio. La usan tanto el escritorio (llamada directa) como la API (para el móvil). Proyecto: `HomeInventory.Application`. No conoce WPF, HTTP ni EF Core concretos.

### Estado implementado de T-2.01 a T-2.06

La base incluye `Result` y `Result<T>` para éxitos y errores esperados, `Error` con código, mensaje y tipo, `ICurrentUser`/`CurrentUser`, `IClock` y `IAppDbContext`. El puerto de datos expone los conjuntos de entidades y `SaveChangesAsync`; Infrastructure lo implementa mediante `AppDbContext`.

En `T-2.02` se completaron los casos de uso de espacios `CU-01` a `CU-07` en `HomeInventory.Application.Spaces`:
- **`CU-01` CreateSpace:** valida el tipo de padre permitido (RN-01), aislamiento por hogar y asignación de diseño inicial.
- **`CU-02` UpdateSpace:** actualiza detalles (nombre, descripción, orden) y parámetros 3D/2D con verificación de invariantes.
- **`CU-03` MoveSpace:** aplica RN-01 y RN-02 impidiendo auto-contención y movimiento hacia descendientes.
- **`CU-04` DeleteSpace:** respeta RN-10 rechazando espacios con subespacios o lotes activos a menos que se indique `Cascade = true`, realizando borrado lógico coordinado.
- **`CU-05` GetSpaceTree:** genera el árbol jerárquico ordenado por `SortOrder` y `Name`, soportando filtro por subárbol.
- **`CU-06` GetSpaceContents:** proyecta en DTO inmutables la información del espacio, hijos directos y lotes con datos del artículo.
- **`CU-07` GetSpaceLayout:** calcula posiciones absolutas acumuladas para el plano 2D/3D a través de `SpaceLayoutService`.

En `T-2.03` se completaron los casos de uso de categorías `CU-10` a `CU-13` en `HomeInventory.Application.Categories`:
- **`CU-10` CreateCategory:** crea categorías no de sistema con nombre único por hogar, icono, color y días de aviso de vencimiento.
- **`CU-11` UpdateCategory:** actualiza propiedades visuales y de alerta comprobando colisiones de nombre con otras categorías y avanzando versión.
- **`CU-12` DefineCategoryField:** añade campos dinámicos a una categoría con clave única, normalización de opciones para tipo `Choice` y ordenación.
- **`CU-13` ListCategories:** lista categorías ordenadas por nombre, con proyección opcional de sus campos dinámicos asociados.

En `T-2.04` se completaron los casos de uso de artículos `CU-20` a `CU-23` en `HomeInventory.Application.Items`:
- **`CU-20` CreateItem:** alta de artículo con su primer lote en un espacio, unidad, stock mínimo y metadatos.
- **`CU-21` UpdateItem:** actualización de propiedades, precio, fechas, garantía, tags, notas y datos extra dinámicos.
- **`CU-22` DeleteItem:** eliminación lógica coordinada del artículo y sus lotes asociados.
- **`CU-23` GetItemDetail:** detalle completo del artículo con desglose de lotes por espacio.

En `T-2.05` se completaron los casos de uso de stock `CU-30` a `CU-35` en `HomeInventory.Application.Stock`:
- **`CU-30` AddStock:** entrada de stock creando nuevo lote con fecha de vencimiento y registro de movimiento.
- **`CU-31` RemoveStock:** salida o consumo de stock descontando cantidad y registrando movimiento.
- **`CU-32` AdjustStock:** ajuste de inventario con motivo y registro de movimiento.
- **`CU-33` TransferLot:** traslado total o parcial de un lote a otro espacio con fusión automática si coincide vencimiento (RN-08).
- **`CU-34` MoveItem:** traslado de todos los lotes activos de un artículo hacia un espacio destino.
- **`CU-35` GetMovementHistory:** historial cronológico de movimientos de stock con filtrado por artículo o lote.

En `T-2.06` se completó la búsqueda `CU-40` en `HomeInventory.Application.Search`:
- **`CU-40` SearchItems:** búsqueda con integración de servicio FTS5 (`ISearchService`), preservación de ranking BM25, filtros por categoría, espacio y estado (`LowStock`, `OutOfStock`, `ExpiringSoon` evaluado con `IClock` y RN-07), y resolución jerárquica de la ruta de ubicación (breadcrumb: `Casa › Habitación › Mueble`).


## 2. Patrón de caso de uso

Cada caso de uso es una clase con un comando (o consulta), un validador y un manejador:

```csharp
public sealed record TransferLotCommand(Guid LotId, Guid DestinationSpaceId, decimal Quantity);

public sealed class TransferLotHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public async Task<Result> HandleAsync(TransferLotCommand command, CancellationToken cancellation_token)
    {
        var source_lot = await _db_context.StockLots
            .FirstOrDefaultAsync(lot => lot.Id == command.LotId, cancellation_token);
        if (source_lot is null) return Result.Failure(StockErrors.LotNotFound);

        var transfer_result = source_lot.TransferTo(command.DestinationSpaceId, command.Quantity, _clock.UtcNow);
        if (transfer_result.IsFailure) return transfer_result;

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
```

La lógica de negocio vive en el dominio (`TransferTo`); el manejador solo orquesta.

## 3. Piezas comunes

| Pieza | Descripción |
|---|---|
| `Result` y `Result<T>` | Resultado con éxito o error tipado. Evita excepciones para casos esperados |
| `Error` | Código estable (`Stock.LotNotFound`), mensaje en español y tipo (validación, no encontrado, conflicto, no autorizado) |
| Validadores | FluentValidation, uno por comando |
| `IAppDbContext` | Puerto de acceso a datos que expone los conjuntos de entidades. Lo implementa Infrastructure. Se usa EF Core directamente tras esta interfaz (sin patrón repositorio) para mantenerlo simple |
| `ICurrentUser` | Usuario y hogar actuales |
| `IClock` | Hora actual (permite pruebas deterministas) |
| `IFileStorage` | Guardado de fotos cifradas |
| `IBarcodeLookup` | Consulta de códigos de barras (Open Food Facts) |
| Paginación | `PagedResult<T>` con `Page`, `PageSize`, `TotalCount` |

## 4. Catálogo de casos de uso

### Espacios
`CU-01` CreateSpace · `CU-02` UpdateSpace · `CU-03` MoveSpace (valida RN-01 y RN-02) · `CU-04` DeleteSpace · `CU-05` GetSpaceTree · `CU-06` GetSpaceContents · `CU-07` GetSpaceLayout (coordenadas para el plano)

### Categorías
`CU-10` CreateCategory · `CU-11` UpdateCategory · `CU-12` DefineCategoryField · `CU-13` ListCategories

### Artículos
`CU-20` CreateItem (con primer lote) · `CU-21` UpdateItem · `CU-22` DeleteItem · `CU-23` GetItemDetail (datos y ruta de ubicación) · `CU-24` AttachPhoto · `CU-25` LookupBarcode

### Stock
`CU-30` AddStock · `CU-31` RemoveStock · `CU-32` AdjustStock · `CU-33` TransferLot · `CU-34` MoveItem (traslado completo) · `CU-35` GetMovementHistory

### Búsqueda
`CU-40` SearchItems (texto, filtros por categoría, espacio y estado; devuelve coincidencias con su ubicación)

### Préstamos
`CU-50` CreateContact · `CU-51` LendItem · `CU-52` ReturnLoan · `CU-53` ListLoans

### Notificaciones
`CU-60` EvaluateAlerts · `CU-61` ListNotifications · `CU-62` MarkAsRead · `CU-63` SnoozeNotification · `CU-64` DismissNotification · `CU-65` UpdateAlertSettings

### Cuentas
`CU-70` Register · `CU-71` Login · `CU-72` RefreshToken · `CU-73` ChangePassword · `CU-74` ListHouseholdMembers · `CU-75` UpdatePreferences

## 5. Reglas de la capa

- Un caso de uso = una operación del usuario. Las transacciones se cierran con un único `SaveChangesAsync`.
- Siempre se valida la entrada antes de ejecutar y se verifica que los datos pertenezcan al hogar del usuario actual.
- Los errores se devuelven como `Result`; no se lanzan excepciones por reglas de negocio.
- Las consultas de lectura usan proyecciones a DTO (`AsNoTracking`) para ser rápidas.
- Los DTO son `record` inmutables, separados de las entidades. El mapeo se escribe a mano (sin AutoMapper, que pasó a licencia comercial); si crece mucho se evalúa Mapperly (generador de código gratuito).
- Los eventos de dominio se procesan al guardar para generar notificaciones y autoría.

## 6. Pruebas

Pruebas unitarias de cada manejador con base de datos SQLite en memoria (real, no simulada) y reloj falso. Cobertura mínima 80 % (documento 11).

## 7. Documentos relacionados

02 Arquitectura · 03 Dominio · 05 Datos · 06 API
