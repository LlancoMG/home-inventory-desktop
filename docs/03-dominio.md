# 03 · Capa de dominio

*Proyecto Inventario del Hogar · Documento 03 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

El dominio contiene el **núcleo del negocio**: entidades, reglas e invariantes. No conoce bases de datos, pantallas ni red. Proyecto: `HomeInventory.Domain`. Todo lo que aquí se escribe debe poder probarse con pruebas unitarias puras.

## 2. Glosario español ↔ inglés

La documentación usa español; el código usa los nombres ingleses.

| Español | Código |
|---|---|
| Hogar | `Household` |
| Cuenta de usuario | `UserAccount` |
| Preferencias de usuario | `UserPreference` |
| Espacio (casa, habitación, mueble, estante, caja) | `Space` (`Home`, `Room`, `Furniture`, `Shelf`, `Box`) |
| Categoría y campo de categoría | `Category`, `CategoryField` |
| Artículo | `Item` |
| Lote de stock | `StockLot` |
| Movimiento de stock | `StockMovement` |
| Contacto y préstamo | `Contact`, `Loan` |
| Foto o adjunto | `Attachment` |
| Notificación | `Notification` |

## 3. Entidad base

Toda entidad de negocio hereda de `Entity` y tiene: `Id` (Guid v7), `HouseholdId`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `Version` (número que sube con cada cambio, para detectar conflictos) y `DeletedAtUtc` (eliminación lógica).

La base `Entity` y el puerto `IClock` ya están implementados. Las entidades incrementan `Version` mediante `MarkUpdated`; la hora del sistema se encapsula en `SystemClock` para que los casos de uso puedan sustituirla en pruebas.

`Entity.Delete` aplica eliminación lógica y aumenta `Version`; la persistencia la excluye por defecto mediante el filtro global de `AppDbContext`.

## 4. Entidades

### Household (hogar)

`Name` y `MaxAccounts` (límite configurable, por defecto 5). El `Id` del hogar coincide con su `HouseholdId`; el resto de entidades comparten ese identificador. El límite debe estar entre 1 y 50 y no puede quedar por debajo de la cantidad de cuentas existentes.

### Space (espacio)

| Campo | Tipo | Notas |
|---|---|---|
| `ParentId` | Guid? | Nulo solo en `Home` |
| `Type` | `SpaceType` | Home, Room, Furniture, Shelf, Box |
| `Name`, `Description` | texto | Nombre obligatorio |
| `PositionX/Y/Z` | decimal (cm) | **Relativa al padre** |
| `Width`, `Height`, `Depth` | decimal (cm) | Mayores que cero |
| `RotationYDegrees` | decimal | 0 a 359,99 |
| `Color` | texto (hex) | Para plano 2D y 3D |
| `ShapeKind`, `ShapePoints` | enum + texto | Figura del plano; puntos de polígono normalizados entre 0 y 1 |
| `WallPerimeterInitialized` | booleano | Evita regenerar el perímetro estándar si el usuario lo dejó vacío explícitamente |
| `SortOrder` | entero | Orden en listados |

Las coordenadas son locales al padre: si se mueve una habitación, todo lo que contiene se mueve con ella sin modificar a los hijos. Un servicio de diseño (`SpaceLayoutService`) calcula las coordenadas absolutas cuando se necesitan para dibujar.

### SpaceWall y SpaceDoor

`SpaceWall` representa un tramo persistido en coordenadas X/Z locales de un espacio, con extremos, grosor, altura y orden. `SpaceDoor` representa una abertura apoyada en ese tramo: `OffsetCentimeters`, `Width` y `Height` describen su posición y dimensiones. `IsOpening = false` representa una puerta con hoja; `true` representa un hueco sin hoja. Ambas entidades incluyen el hogar y la auditoría/concurrencia común de `Entity`.

Las habitaciones nuevas reciben un perímetro estándar generado a partir de su rectángulo, óvalo o polígono, con 8 cm de grosor y la altura de la habitación. Para habitaciones preexistentes el contorno puede sintetizarse para mostrarlo; al editar paredes, puertas o aberturas se persiste el conjunto completo. Una lista explícitamente vacía se conserva y no vuelve a generar el perímetro.

### Category y CategoryField

`Category`: `Name`, `Icon`, `Color`, `IsSystem`, `ExpiryAlertDays` (opcional).
`CategoryField`: `Key`, `Label`, `DataType` (Text, Number, Date, Boolean, Choice), `IsRequired`, `Options`, `SortOrder`.

Categorías del sistema: Comida, Ropa, Objetos importantes, Herramientas, Documentos, Electrónica, Otros. Campos sugeridos:

- **Comida:** marca, código de barras, vence (se registra en el lote).
- **Ropa:** talla, temporada, color, material.
- **Objetos importantes:** valor estimado, número de serie, garantía hasta, frecuencia de uso.

### Item (artículo)

`CategoryId`, `Name`, `Description`, `Barcode`, `Brand`, `Unit` (`UnitOfMeasure`: unidad, kg, g, litro, ml, paquete), `MinimumStock`, `ExpiryAlertDaysOverride`, `PurchasePrice`, `PurchaseDate`, `WarrantyUntil`, `SerialNumber`, `Tags`, `Notes`, `ExtraData` (valores de los campos de la categoría, almacenados como JSON), `PrimaryAttachmentId`.

Un artículo **no tiene ubicación propia**: la ubicación y la cantidad viven en sus lotes. Al crear un artículo se crea siempre su primer lote.

### StockLot (lote)

`ItemId`, `SpaceId`, `Quantity` (decimal, ≥ 0), `ExpiryDate` (opcional), `ReceivedAt`, `Notes`, `Status` (Active, Depleted).

### StockMovement (movimiento, inmutable)

`ItemId`, `LotId`, `Type` (In, Out, Transfer, Adjustment, Loan, LoanReturn), `Quantity`, `FromSpaceId`, `ToSpaceId`, `Reason`, `OccurredAtUtc`, `UserId`, `DeviceId` (opcional, para sincronización futura).

### Contact y Loan

`Contact`: `Name`, `Phone`, `Notes`. El nombre es obligatorio y se normaliza quitando espacios; teléfono y notas vacíos se guardan como nulos.

`Loan`: `ItemId`, `LotId`, `ContactId`, `Quantity`, `LoanedAt`, `ExpectedReturnDate`, `ReturnedAt`, `Status` (Open, Returned, Overdue), `Notes`. `Status` solo persiste `Open` o `Returned`: `Overdue` se deduce con `EffectiveStatus(today)` comparando `ExpectedReturnDate` con la fecha actual, de modo que no hace falta una tarea que reescriba filas. `Return` exige que el préstamo siga abierto; un préstamo devuelto no puede volver a devolverse.

### Attachment (foto)

`OwnerType` (Item, Space), `OwnerId`, `StoragePath` (archivo cifrado), `ThumbnailPath`, `ContentType`, `SizeBytes`, `IsPrimary`.

### UserAccount (cuenta)

`Username`, `NormalizedUsername` (para búsquedas sin distinguir mayúsculas), `DisplayName`, `PasswordHash`, `FailedLoginAttempts`, `LockoutEndUtc`, `LastLoginAtUtc`, `PasswordChangedAtUtc`.

El dominio no calcula el hash: recibe un valor ya procesado por `IPasswordHasher`. `RecordFailedLogin` incrementa el contador y activa el bloqueo al alcanzar el máximo; `RecordSuccessfulLogin` y `ChangePassword` reinician el contador y el bloqueo. La normalización del nombre de usuario y el límite de longitud también se validan aquí.

### Notification

`UserId` (nulo = todo el hogar), `Type`, `Severity` (Info, Warning, Critical), `Title`, `Message`, `EntityType`, `EntityId`, `DedupeKey`, `CreatedAtUtc`, `ReadAtUtc`, `SnoozedUntilUtc`, `DismissedAtUtc`, `ResolvedAtUtc`. `MarkAsRead`, `Snooze`, `Dismiss`, `Resolve` y `Reopen` aplican el ciclo de vida; `Reopen` reactiva un aviso resuelto cuando la condición vuelve y no toca los descartados. `IsVisibleAt` oculta descartadas, resueltas y pospuestas. Detalle en el documento 09.

### Ajustes

`AlertSettings` por hogar: días de aviso de vencimiento (14), de garantía (14) y de préstamo (3), cada uno entre 0 y 365. La fila usa el identificador del hogar como clave y el evaluador aplica la prioridad artículo → categoría → hogar. `UserPreference` por cuenta: tema (oscuro por defecto), idioma (`es` por defecto) y unidad por defecto para artículos nuevos (`Unit`). La fila usa el identificador del usuario como clave, por lo que existe como máximo una preferencia por cuenta.

### Estado implementado del bloque inicial

La base actual incluye `Category`, `CategoryField` e `Item` con validaciones de hogar, nombre, stock mínimo, cantidad inicial y propietario. Los campos de tipo `Choice` normalizan sus opciones y rechazan claves duplicadas dentro de una categoría. `Category.Update` permite actualizar nombre, icono, color y días de aviso respetando la versión de concurrencia. La creación de un artículo devuelve también su primer `StockLot`, asociado al mismo `ItemId`, como exige el alta inicial del artículo.

El bloque de stock implementado añade `ReceivedAt` y `Notes` a `StockLot`, traslado parcial mediante `StockTransfer`, fusión de lotes compatibles y `StockMovement` inmutable. La fusión exige el mismo hogar, artículo, espacio y vencimiento; los movimientos validan cantidades positivas y los espacios requeridos por cada tipo.

También están implementados `Dimensions`, `Position3D` y `Quantity` como objetos de valor inmutables con validación. `Space.UpdateLayout` aplica cambios de posición, dimensiones, rotación y color, y `SpaceLayoutService` transforma las coordenadas locales en posiciones absolutas acumulando la jerarquía y rechazando padres inexistentes.

La jerarquía de `Space` valida los padres permitidos y rechaza tanto el propio espacio como cualquiera de sus descendientes durante un movimiento. `Space.UpdateDetails` permite actualizar nombre, descripción y orden manteniendo la versión de concurrencia.

En `T-4.01` se añadió `UserAccount` con nombre de usuario normalizado, hash opcionalmente versionado, intentos fallidos y bloqueo temporal. El dominio no conoce PBKDF2 ni DPAPI; solo conserva el hash y aplica las reglas de bloqueo.

En `T-4.02` se añadió `Household`, con nombre y límite de cuentas configurable. El alta de cuentas consulta ese límite antes de crear una `UserAccount`; la reducción del límite se rechaza si dejaría fuera a cuentas existentes.

En `T-4.05` se añadió `UserPreference`, con tema, idioma y unidad por defecto. Valida que el hogar y el usuario no estén vacíos, normaliza el idioma a minúsculas y limita su longitud; `Update` sube la versión y actualiza la fecha de modificación.

En `T-5.02` se añadió `RefreshToken` con `UserId`, `TokenHash`, `ExpiresAtUtc`, `RevokedAtUtc` y `ReplacedByTokenHash`. Valida hogar, usuario, hash y vencimiento; `IsActive` comprueba vigencia y `Revoke` registra la fecha y el hash del token de reemplazo. El valor original del token no forma parte del dominio persistido. **Retirada el 2026-12-09:** la entidad solo servía a las sesiones de la API móvil (ADR-024) y se eliminó junto con su tabla (migración `RemoveRefreshTokens`).

En `T-8.01` se añadieron `Contact` y `Loan` con las columnas descritas arriba. El préstamo valida hogar, identificadores, cantidad positiva y fecha de devolución no anterior al alta. `StockMovement` exige espacio origen en `Loan` y espacio destino en `LoanReturn`, de modo que el descuento y la reposición siempre dejan rastro (RN-11).

En `T-9.11` y la estabilización del editor se añadieron `SpaceWall` y `SpaceDoor`; `IsOpening` distingue puertas de huecos sin hoja. El perímetro estándar se deriva de la figura de la habitación. La marca `WallPerimeterInitialized` distingue un perímetro pendiente de sintetizar de una edición guardada intencionalmente vacía.

## 5. Reglas de negocio

| ID | Regla |
|---|---|
| RN-01 | Jerarquía permitida: `Home` es raíz; `Room` va en `Home`; `Furniture` en `Room`; `Shelf` en `Furniture`; `Box` en `Room`, `Furniture` o `Shelf` |
| RN-02 | Al mover un espacio no puede quedar dentro de sí mismo ni de un descendiente; el nuevo padre debe cumplir RN-01 |
| RN-03 | La cantidad de un lote nunca es negativa; con cantidad 0 el lote pasa a `Depleted` |
| RN-04 | Stock disponible de un artículo = suma de lotes activos |
| RN-05 | Stock propio = disponible + cantidad en préstamo abierto |
| RN-06 | Stock bajo cuando el stock propio es menor o igual al stock mínimo (solo si hay mínimo definido) |
| RN-07 | Vence pronto cuando `ExpiryDate - hoy` es menor o igual a los días de aviso. Prioridad de configuración: artículo, categoría, hogar (14 por defecto). Vencido cuando `ExpiryDate < hoy` |
| RN-08 | Un traslado parcial divide el lote; si en el destino ya hay un lote del mismo artículo y vencimiento, se fusionan |
| RN-09 | Los movimientos no se editan ni se borran: un error se corrige con un movimiento de ajuste |
| RN-10 | No se elimina un espacio con contenido: primero se mueve el contenido o se confirma la eliminación en cascada |
| RN-11 | Un préstamo descuenta del lote (movimiento `Loan`) y la devolución repone en el espacio elegido (movimiento `LoanReturn`) |
| RN-12 | Los lotes solo pueden estar en espacios de tipo `Room`, `Furniture`, `Shelf` o `Box` |
| RN-13 | Cada modificación incrementa `Version`; una escritura con versión antigua se rechaza como conflicto |
| RN-14 | Máximo de 5 cuentas por hogar (límite configurable) |

## 6. Objetos de valor

`Dimensions` (ancho, alto, profundidad), `Position3D` (x, y, z), `Quantity` (valor y unidad), `ExpiryPolicy` (resolución de días de aviso). Son inmutables y se validan al crearse.

## 7. Eventos de dominio

`StockChanged`, `LotExpiryApproaching`, `ItemMoved`, `SpaceMoved`, `LoanCreated`, `LoanReturned`. El diseño los prevé para una fase posterior; por ahora la autoría se sella al guardar en `AppDbContext` y las notificaciones de cambios entre usuarios las genera la capa de aplicación antes del mismo `SaveChangesAsync`.

## 8. Pruebas esperadas

Por cada regla RN-xx, al menos una prueba que la verifique y otra que verifique el caso inválido. Ver documento 11.

La validación ejecutada el 14/10/2026 contiene 37 pruebas unitarias del dominio y alcanza un 84,07 % de cobertura de líneas. La cobertura todavía corresponde solo a las entidades implementadas; se ampliará al completar persistencia.

## 9. Documentos relacionados

01 Requisitos · 04 Aplicación · 05 Datos · 09 Notificaciones
