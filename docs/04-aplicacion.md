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
- **`CU-40` SearchItems:** búsqueda con integración de servicio FTS5 (`ISearchService`), preservación de ranking BM25, filtros por categoría, espacio y estado (`LowStock`, `OutOfStock`, `ExpiringSoon` evaluado con `IClock` y RN-07), y resolución jerárquica de la ruta de ubicación (breadcrumb: `Casa › Habitación › Mueble`). Desde 2026-11-06 también resuelve el código de barras por coincidencia exacta antes de combinar con FTS5, para que el escaneo móvil encuentre artículos antiguos sin reindexar.

En `T-4.01` se añadió la base de cuentas en `HomeInventory.Application.Users`:
- **`CU-70` Register:** crea una cuenta en el hogar actual con nombre de usuario normalizado y contraseña validada por la política mínima.
- **`CU-71` Login:** verifica la contraseña con `IPasswordHasher`, registra intentos fallidos y bloquea temporalmente la cuenta al alcanzar el máximo.
- **`CU-73` ChangePassword:** exige la contraseña actual, valida la nueva y actualiza el hash; el bloqueo y los intentos fallidos se reinician.
- **`IPasswordHasher`:** puerto de hash/verificación. Infrastructure lo implementa con PBKDF2-HMAC-SHA256 y sal aleatoria.
- **`PasswordPolicy` e `IdentityPolicy`:** política de contraseña (mínimo 8 caracteres, al menos una letra y un número) y bloqueo tras 5 intentos fallidos durante 15 minutos.
En `T-4.02` se añadió el hogar y el límite de cuentas:
- **`Household`:** nombre y `MaxAccounts` configurable (por defecto 5, rango 1–50); `Id` coincide con el hogar actual.
- **`RegisterUserHandler`:** consulta el hogar y rechaza el alta con `User.AccountLimitReached` si ya se alcanzó el límite.
- **`GetHouseholdHandler` / `UpdateHouseholdHandler`:** leen y actualizan nombre y límite; no permiten bajar el límite por debajo de las cuentas existentes.
- **`CU-74 ListHouseholdMembers`:** lista las cuentas del hogar con último acceso y estado de bloqueo.

En `T-4.03` se conectaron las pantallas de cuenta con esos casos de uso:
- **`LoginWindow`:** usuario y contraseña, aviso cuando aún no hay cuentas y acceso al registro.
- **`RegisterWindow`:** alta con nombre visible opcional, confirmación de contraseña y política mínima; al crear la cuenta la sesión queda iniciada.
- **`ChangePasswordWindow`:** contraseña actual, nueva y confirmación; se abre desde el botón «Cuenta» de la ventana principal.
- **`SessionService`:** mantiene la sesión activa, implementa `ICurrentUser`, abre un contexto por operación y expone login, registro, cambio de contraseña, hogar y miembros.
- El arranque de la aplicación exige iniciar sesión; si se cancela, la aplicación se cierra.

En `T-4.04` la sesión real sustituyó al usuario local fijo:
- `SessionService` es el `ICurrentUser` que recibe `InventoryService`; cada operación abre un contexto con el usuario autenticado.
- `AppDbContext.SaveChanges` y `SaveChangesAsync` sellan `CreatedByUserId` y `UpdatedByUserId` en las entidades nuevas o modificadas, sin cambiar las firmas de los casos de uso.
- Las lecturas y escrituras siguen limitadas por `HouseholdId` mediante el filtro global.

En `T-4.05` se añadieron las preferencias por cuenta:
- **`GetPreferencesHandler`:** devuelve tema, idioma y unidad por defecto; si la cuenta aún no tiene fila, responde con los valores predeterminados.
- **`UpdatePreferencesHandler`:** crea o actualiza la preferencia del usuario autenticado y valida los valores con el dominio.
- **`PreferencesWindow`:** permite elegir tema, idioma (por ahora `es`) y unidad por defecto desde el botón de ajustes (⚙).
- El botón de tema de la barra superior guarda el cambio; la unidad elegida se propone al crear un artículo nuevo.

En `T-5.02` se implementó `CU-72 RefreshToken` en `HomeInventory.Application.Users`:
- **`AuthSessionService`:** crea la sesión, rota el refresco y lo revoca; usa `IAppDbContext`, `IClock` y el puerto `IAccessTokenIssuer`.
- **`RefreshToken`:** entidad de dominio con hash, vencimiento, revocación y hash de reemplazo; el token original nunca se persiste.
- **`IAccessTokenIssuer`:** puerto que la capa Api implementa con JWT; mantiene Application independiente de ASP.NET Core.
- Los errores de refresco inválido se exponen como `Auth.InvalidRefreshToken` (`401`) y los cuerpos vacíos como `Auth.RefreshTokenRequired` (`400`).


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
| `Error` | Código estable (`Stock.LotNotFound`), mensaje en español y tipo (validación, no encontrado, conflicto, no autorizado, servicio no disponible) |
| Validadores | FluentValidation, uno por comando |
| `IAppDbContext` | Puerto de acceso a datos que expone los conjuntos de entidades. Lo implementa Infrastructure. Se usa EF Core directamente tras esta interfaz (sin patrón repositorio) para mantenerlo simple |
| `ICurrentUser` | Usuario y hogar actuales |
| `IPasswordHasher` | Hash y verificación de contraseñas; la implementación PBKDF2 vive en Infrastructure |
| `IClock` | Hora actual (permite pruebas deterministas) |
| `IFileStorage` | Guardado de fotos cifradas |
| `IBarcodeLookup` | Consulta de códigos de barras (Open Food Facts) |
| Paginación | `PagedResult<T>` con `Page`, `PageSize`, `TotalCount` |

### Consulta de códigos de barras

`LookupBarcodeHandler` (`CU-25`) normaliza el código, exige entre 6 y 14 dígitos ASCII y delega en el puerto `IBarcodeLookup`; devuelve `Barcode.Empty` o `Barcode.InvalidFormat` antes de consultar. Infrastructure implementa el puerto con Open Food Facts y una caché en memoria (ADR-021). El resultado es un `BarcodeProductDto` con `Barcode`, `Name`, `Brand`, `Quantity`, `ImageUrl` y `Source`, pensado solo para completar el formulario: el artículo no se guarda hasta que el usuario lo confirma.

## 4. Catálogo de casos de uso

### Espacios
`CU-01` CreateSpace · `CU-02` UpdateSpace · `CU-03` MoveSpace (valida RN-01 y RN-02) · `CU-04` DeleteSpace · `CU-05` GetSpaceTree · `CU-06` GetSpaceContents · `CU-07` GetSpaceLayout (coordenadas para el plano)

El editor de escritorio también usa `GetSpaceOpeningsHandler` para leer paredes y puertas de un espacio y `SaveSpaceOpeningsHandler` para reemplazar el conjunto completo de paredes y sus puertas/aberturas. El guardado valida todos los tramos y huecos antes de persistir, y marca el perímetro como inicializado incluso cuando la lista está vacía. `CreateSpace` genera paredes estándar desde la figura de una habitación y `UpdateSpace` actualiza ese perímetro cuando todavía corresponde al perímetro estándar, conservando las aberturas válidas. Estos casos se usan localmente en el escritorio; no hay endpoints API para guardar paredes o aberturas.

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

Implementados en `T-8.01` dentro de `HomeInventory.Application.Loans`:

- `CreateContactHandler` valida y normaliza el contacto; devuelve `ContactDto`.
- `LendItemHandler` comprueba lote y contacto, descuenta la cantidad del lote y registra el movimiento `Loan`, todo en un único `SaveChangesAsync`. Devuelve el identificador del préstamo. Si la cantidad supera el stock falla con `Loan.InvalidQuantity` sin tocar la base.
- `ReturnLoanHandler` devuelve el préstamo completo: repone la cantidad en el espacio destino con movimiento `LoanReturn` y, si existe un lote activo del mismo artículo, espacio y vencimiento, se fusiona con él. Devuelve el identificador del lote destino.
- `ListLoansHandler` proyecta `LoanDto` con los nombres de artículo y contacto, calcula el estado efectivo con `IClock` (incluido `Overdue`) y ordena los vencidos primero y los devueltos al final. El filtro `Status` se aplica sobre ese estado calculado.
- `ListContactsHandler` y `ListLendableLotsHandler` alimentan la pantalla de escritorio: el segundo devuelve solo lotes activos con stock, con unidad y ruta de ubicación (`Casa › Cocina › Alacena`). `T-8.02` los usa para el alta de préstamos y la devolución elige el espacio destino entre los contenedores válidos.

### Notificaciones
`CU-60` EvaluateAlerts · `CU-61` ListNotifications · `CU-62` MarkAsRead · `CU-63` SnoozeNotification · `CU-64` DismissNotification · `CU-65` UpdateAlertSettings

Implementados en `T-8.03` dentro de `HomeInventory.Application.Notifications`:

- `ListNotificationsHandler` devuelve los avisos visibles para la cuenta (los suyos y los del hogar), excluye descartados, resueltos y pospuestos hasta una fecha futura, y ordena por severidad y fecha descendente. `OnlyUnread` permite alimentar el contador de la campana.
- `MarkNotificationAsReadHandler` y `MarkAllNotificationsAsReadHandler` marcan como leídas una o todas las notificaciones activas; son idempotentes.
- `SnoozeNotificationHandler` pospone hasta una fecha futura y `DismissNotificationHandler` descarta. Las notificaciones ajenas se tratan como inexistentes (`Notification.NotFound`).

Implementado en `T-8.04`:

- `EvaluateAlertsHandler` (`CU-60`) revisa lotes activos, artículos y préstamos con `IClock`. Genera `Expired` o `ExpiryApproaching` según el umbral `Item.ExpiryAlertDaysOverride ?? Category.ExpiryAlertDays ?? AlertSettings.ExpiryAlertDays ?? 14`; `OutOfStock` o `LowStock` solo si `MinimumStock > 0`; `WarrantyExpiring` dentro del umbral del hogar (14 por defecto); `LoanOverdue` o `LoanDueSoon` con 3 días de antelación por defecto. Los avisos son del hogar (`UserId = null`) y llevan la ruta de ubicación en el mensaje.
- La clave de deduplicación es estable: `tipo:entidad:Guid:fecha` (`yyyyMMdd` del vencimiento, garantía o devolución) o `current` para stock. Una segunda evaluación no duplica avisos.
- Si la condición desaparece, el aviso activo se resuelve; si reaparece, un aviso resuelto se reabre. Los descartados por el usuario y `ChangedByOther` nunca se resuelven automáticamente. Devuelve `AlertEvaluationResult` con los contadores de creados, reabiertos y resueltos.

Implementado en `T-8.05`:

- `AlertEvaluationBackgroundService` (Api) ejecuta `EvaluateAlertsHandler` en un ámbito propio al arrancar y después cada hora, con `PeriodicTimer` y cancelación limpia. El host lo activa con `AddHomeInventoryAlertEvaluation`; los errores se registran sin detener el servicio.

Implementado en `T-8.06`:

- `GetAlertSettingsHandler` y `UpdateAlertSettingsHandler` (`CU-65`) leen y guardan los umbrales del hogar. Sin fila devuelven los valores por defecto (14, 14 y 3) sin crearla; la primera actualización hace upsert y las siguientes modifican la misma fila. Los valores deben estar entre 0 y 365.
- `EvaluateAlertsHandler` aplica la prioridad artículo → categoría → hogar para el vencimiento, y toma del hogar los umbrales de garantía y préstamo.
- `SearchItemsHandler` usa el mismo umbral del hogar en el filtro `ExpiringSoon`.

Implementado en `T-8.07`:

- La fachada de escritorio `IInventoryService`/`InventoryService` expone `GetNotificationsAsync` (con `only_unread`), `MarkNotificationAsReadAsync`, `MarkAllNotificationsAsReadAsync`, `SnoozeNotificationAsync` y `DismissNotificationAsync`, reutilizando `CU-61` a `CU-64` con el usuario y el reloj de la app. `MainViewModel` usa el listado filtrado para el contador de la campana.

Implementado en `T-8.08`:

- `ChangedByOtherNotifications.NotifyItemChangedAsync` genera avisos `ChangedByOther` (tipo `Info`) para todos los miembros del hogar excepto el autor. Se invoca antes del `SaveChangesAsync` de `MoveItem`, `DeleteItem`, `AddStock`, `RemoveStock`, `AdjustStock` y `TransferLot`, de modo que el cambio y el aviso se guardan en la misma transacción.
- La clave de deduplicación `ChangedByOther:Item:{artículo}:{autor}:{destinatario}:{yyyyMMdd}` agrupa los cambios del mismo artículo, autor y día. El aviso guarda el nombre del artículo (incluso si ya se eliminó lógicamente) y el nombre visible del autor. `EvaluateAlertsHandler` no resuelve ni reabre estos avisos.

### Cuentas
`CU-70` Register · `CU-71` Login · `CU-72` RefreshToken · `CU-73` ChangePassword · `CU-74` ListHouseholdMembers · `CU-75` UpdatePreferences

## 5. Reglas de la capa

- Un caso de uso = una operación del usuario. Las transacciones se cierran con un único `SaveChangesAsync`.
- Siempre se valida la entrada antes de ejecutar y se verifica que los datos pertenezcan al hogar del usuario actual.
- Los errores se devuelven como `Result`; no se lanzan excepciones por reglas de negocio.
- Las consultas de lectura usan proyecciones a DTO (`AsNoTracking`) para ser rápidas.
- Los DTO son `record` inmutables, separados de las entidades. El mapeo se escribe a mano (sin AutoMapper, que pasó a licencia comercial); si crece mucho se evalúa Mapperly (generador de código gratuito).
- La autoría se sella al guardar; los avisos de cambios de otros usuarios se generan en la capa de aplicación antes del mismo `SaveChangesAsync`, sin infraestructura de eventos de dominio.

## 6. Pruebas

Pruebas unitarias de cada manejador con base de datos SQLite en memoria (real, no simulada) y reloj falso. Cobertura mínima 80 % (documento 11).

## 7. Documentos relacionados

02 Arquitectura · 03 Dominio · 05 Datos · 06 API
