# 05 · Capa de datos

*Proyecto Inventario del Hogar · Documento 05 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

Describe cómo se guardan los datos: motor, cifrado, modelo, búsqueda, fotos, migraciones y respaldo. Proyecto: `HomeInventory.Infrastructure`.

## 2. Motor y cifrado

- **SQLite** con **SQLCipher** (cifrado AES-256 de todo el archivo) usando EF Core. Paquetes orientativos: `Microsoft.EntityFrameworkCore.Sqlite.Core` y `SQLitePCLRaw.bundle_e_sqlcipher` (verificar versiones y licencias al instalar).
- Modo WAL activado para buenas lecturas concurrentes (escritorio, asistente y evaluación de alertas en el mismo proceso).
- **Spike T-1.08 completado:** `SQLitePCLRaw.bundle_e_sqlcipher` 2.1.11 permite abrir una base cifrada y crear tablas FTS5 con `unicode61 remove_diacritics 2`. Se mantiene SQLCipher como proveedor; no hace falta la alternativa de tabla de búsqueda propia.
- **Una sola instancia propietaria de la base:** la app de escritorio; el asistente de Telegram corre dentro de ella.

## 3. Ubicación de los datos

```text
%LOCALAPPDATA%\HomeInventory\
  data\inventory.db        base cifrada
  data\photos\{guid}.bin   fotos cifradas
  data\thumbs\{guid}.bin   miniaturas cifradas
  backups\                 copias
  logs\                    registros
  data\telegram.lastsync.json  último update_id del asistente
```

La ruta se configura por variable o ajuste para poder cambiarla (por ejemplo, a otro disco).

## 4. Gestión de la clave

1. En el primer arranque se genera una clave aleatoria de 256 bits.
2. Se guarda protegida con **DPAPI de Windows** (`ProtectedData`, ámbito usuario actual).
3. Se ofrece **exportar una clave de recuperación** (texto) para guardar fuera de la PC.
4. Aviso en pantalla: si se pierde la clave y la copia, los datos no se pueden recuperar.
5. Las fotos se cifran con **AES-256-GCM**, con una clave derivada de la clave maestra.

## 5. Modelo de datos

```mermaid
erDiagram
  HOUSEHOLD ||--o{ SPACE : tiene
  SPACE ||--o{ SPACE_WALL : delimita
  SPACE_WALL ||--o{ SPACE_DOOR : contiene
  HOUSEHOLD ||--o{ USER_ACCOUNT : tiene
  SPACE ||--o{ SPACE : contiene
  SPACE ||--o{ STOCK_LOT : guarda
  CATEGORY ||--o{ ITEM : clasifica
  CATEGORY ||--o{ CATEGORY_FIELD : define
  ITEM ||--o{ STOCK_LOT : posee
  ITEM ||--o{ ATTACHMENT : tiene
  STOCK_LOT ||--o{ STOCK_MOVEMENT : registra
  ITEM ||--o{ LOAN : prestado
  CONTACT ||--o{ LOAN : recibe
  USER_ACCOUNT ||--o{ NOTIFICATION : recibe
```

Las columnas siguen las entidades del documento 03. Tablas en `snake_case` plural (`stock_lots`, `stock_movements`, `space_walls`, `space_doors`). `space_walls` pertenece a un espacio; `space_doors` pertenece a un tramo y guarda el desplazamiento, ancho, altura e indicador `IsOpening`.

## 6. Convenciones de tablas

- Clave primaria `id` (Guid v7, guardado como texto o blob); sin autoincrementales.
- Todas las tablas de negocio llevan `household_id`, `created_at_utc`, `updated_at_utc`, `version`, `deleted_at_utc`.
- **Filtros globales de EF Core:** excluyen eliminados lógicos y limitan al hogar del usuario actual.
- **Concurrencia:** `Version` como token de concurrencia; un `UPDATE` con versión vieja falla y se informa como conflicto.
- Fechas en UTC; el vencimiento de un lote es una fecha sin hora.
- `ExtraData` del artículo en una columna JSON.
- Cantidades como `decimal` (en SQLite se guardan como texto o entero escalado; definir en T-1.07 y probar los redondeos).

### Estado implementado de T-1.07

`HomeInventory.Infrastructure.Persistence.AppDbContext` configura las entidades actuales (`spaces`, `categories`, `category_fields`, `items`, `stock_lots` y `stock_movements`) con índices iniciales, conversiones de cantidades decimales a texto y campos JSON para datos dinámicos. Todas las consultas aplican `HouseholdId` y excluyen `DeletedAtUtc`; `Version` se configura como token de concurrencia optimista. La integración se prueba con SQLite en memoria.

Las versiones de EF Core y SQLite se gestionan en `Directory.Packages.props`. La dependencia nativa `SQLitePCLRaw.lib.e_sqlite3` queda fijada en `2.1.14`, posterior a la versión marcada como vulnerable por NuGet.

La migración `InitialCreate` se generó en `Persistence/Migrations/` y se aplicó correctamente a una base temporal mediante `dotnet-ef`. `SystemCategorySeeder` crea de forma idempotente las siete categorías del sistema y sus diez campos iniciales por hogar. Las migraciones generadas se excluyen de la cobertura mediante `coverlet.runsettings`.

En `T-4.01` se añadió la tabla `user_accounts` con `Username`, `NormalizedUsername`, `DisplayName`, `PasswordHash`, `FailedLoginAttempts`, `LockoutEndUtc`, `LastLoginAtUtc` y `PasswordChangedAtUtc`. El índice único `(HouseholdId, NormalizedUsername)` impide cuentas duplicadas dentro de un hogar y acelera el inicio de sesión. La migración `AddUserAccounts` es incremental y no destructiva.

En `T-4.02` se añadió `households` (`Name`, `MaxAccounts`) y su migración `AddHouseholds`. Al abrir una base existente, `InventoryDatabase` crea el hogar actual si aún no existe, con nombre «Mi hogar» y límite 5. El identificador del hogar se conserva en `household.id`.

En `T-4.05` se añadió `user_preferences` (`Id`, `UserId`, `Theme`, `Language`, `DefaultUnit` y las columnas comunes de auditoría). `Id` coincide con `UserId` y el índice único `UserId` impide más de una preferencia por cuenta. La migración `AddUserPreferences` es incremental y no destructiva.

En `T-5.02` se añadió `refresh_tokens` (`Id`, `UserId`, `TokenHash`, `ExpiresAtUtc`, `RevokedAtUtc`, `ReplacedByTokenHash` y las columnas comunes de auditoría). `TokenHash` es único y guarda SHA-256; el token original nunca se persiste. `ReplacedByTokenHash` permite auditar la rotación. La migración `AddRefreshTokens` es incremental y no destructiva. **Retirada el 2026-12-09:** la migración `RemoveRefreshTokens` borra la tabla y sus dos índices (ADR-024). Solo contenía huellas de sesiones del móvil; ninguna otra tabla tenía claves foráneas hacia ella.

En `T-8.01` se añadieron `contacts` (`Name`, `Phone`, `Notes`) y `loans` (`ItemId`, `LotId`, `ContactId`, `Quantity`, `LoanedAtUtc`, `ExpectedReturnDate`, `ReturnedAtUtc`, `Status`, `Notes`). `Status` se guarda como texto (`Open`/`Returned`; el vencido se calcula) e incluye los índices `(Status, ExpectedReturnDate)`, `ItemId` y `ContactId`. Las migraciones `AddContacts` y `AddLoans` son incrementales y no destructivas.

En `T-8.06` se añadió `alert_settings` (`Id`, `ExpiryAlertDays`, `WarrantyAlertDays`, `LoanDueSoonDays` y las columnas comunes de auditoría). `Id` coincide con `HouseholdId`, de modo que existe como máximo una configuración por hogar; el filtro global limita las consultas al hogar actual. La migración `AddAlertSettings` es incremental y no destructiva.

En `T-9.11` se añadieron `space_walls` y `space_doors` para persistir la geometría de paredes y sus huecos. `AddSpaceOpenings` agrega ambas tablas; `AddWallOpenings` añade `IsOpening` con valor predeterminado `false`, preservando las puertas existentes. `AddWallPerimeterInitialization` añade `spaces.WallPerimeterInitialized` para conservar perímetros vacíos elegidos explícitamente y evitar que el perímetro estándar se regenere al cargar el plano.

## 7. Índices sugeridos

| Tabla | Índice | Para qué |
|---|---|---|
| `spaces` | `(household_id, parent_id)` | Árbol de espacios |
| `stock_lots` | `(space_id)`, `(item_id)`, `(expiry_date)` | Contenido de un espacio, lotes de un artículo, avisos de vencimiento |
| `items` | `(household_id, category_id)`, `(barcode)` | Filtros y búsqueda por código |
| `stock_movements` | `(item_id, occurred_at_utc)` | Historial |
| `households` | `(household_id)` único | Hogar actual y límite de cuentas |
| `user_accounts` | `(household_id, normalized_username)` único | Inicio de sesión y unicidad de cuentas |
| `user_preferences` | `(user_id)` único | Una preferencia por cuenta |
| `notifications` | `(dedupe_key)` único, `(user_id, read_at_utc)` | Bandeja y deduplicación |
| `alert_settings` | `(id)` PK (= `household_id`) | Una configuración de umbrales por hogar |
| `loans` | `(status, expected_return_date)` | Préstamos vencidos |

## 8. Búsqueda de texto completo (FTS5)

- Tabla virtual `items_search` (contenido: nombre, descripción, marca, etiquetas, notas, nombre de la categoría y de la ubicación) con tokenizador `unicode61 remove_diacritics 2` para ignorar tildes y mayúsculas.
- Se mantiene sincronizada con disparadores (`TRIGGER`) o con una actualización desde la capa de aplicación al guardar.
- Búsqueda por prefijo (`pan*`) para resultados mientras se escribe y ordenación por relevancia (`bm25`).
- Se crea con SQL manual dentro de una migración; EF Core no la gestiona.
- Los resultados incluyen la ruta de ubicación (Casa › Cocina › Alacena › Estante 2).

`Fts5SearchService` crea e indexa `items_search` con parámetros SQLite y limita cada consulta al `HouseholdId` del contexto. La búsqueda usa prefijos y `bm25`; el spike y la prueba de integración confirman que `unicode61 remove_diacritics 2` encuentra texto con y sin tildes. La migración `AddItemsSearchFts5` crea la tabla virtual después de `InitialCreate`.

El código de barras no forma parte de `items_search`. `SearchItemsHandler` lo busca por coincidencia exacta en `items` y coloca esas coincidencias primero, deduplicadas con los resultados de FTS5; así el escaneo funciona con artículos ya guardados sin necesidad de reindexar ni cambiar el esquema.

La consulta a Open Food Facts (`T-6.10`) no modificaba el esquema y se retiró con la API móvil (ADR-024).

## 9. Fotos

- Se guardan en el sistema de archivos (no dentro de la base) para no inflarla.
- Al subir: se redimensiona (máximo 1600 px de lado mayor) y se genera una miniatura de 256 px con SkiaSharp; ambas se cifran.
- Una foto principal por artículo o espacio y las adicionales que se quieran.
- Descarga siempre a través de la aplicación (descifrando en memoria).
- El asistente de F14 no guarda las fotos que analiza: las procesa en memoria, las reencodifica sin metadatos y las descarta. No usa el almacenamiento cifrado de adjuntos.

## 10. Migraciones

- Migraciones de EF Core, incrementales y versionadas. Nunca se edita una migración ya aplicada.
- Antes de aplicar una migración al arrancar se **hace una copia de la base**.
- Los datos semilla (categorías y campos del sistema) son idempotentes.
- `AddWallOpenings` añade `IsOpening` a `space_doors` con valor predeterminado `false`; así las puertas existentes conservan su interpretación y el editor puede persistir huecos sin hoja ni cambio en los datos de la habitación.
- `AddWallPerimeterInitialization` añade `spaces.WallPerimeterInitialized`. Las habitaciones nuevas guardan paredes estándar; en espacios antiguos el plano puede dibujar el perímetro estándar mientras el indicador sea `false`. Al guardar explícitamente paredes, puertas o aberturas se marca como inicializado, incluso si el usuario dejó el perímetro vacío, para no regenerarlo después.
- F14 no agrega tablas ni migraciones: los estados pendientes del asistente viven en memoria y las fotos analizadas no se persisten.
- `AddUserRoles` (`T-11.03`, 2026-12-10) añade `user_accounts.Role` (texto, máx. 16) con valor predeterminado `Administrator`: las cuentas existentes conservan todos sus permisos y las nuevas se crean como `Editor` desde la aplicación. Es aditiva; la prueba `AddUserRolesMigrationTests` la aplica sobre una base SQLCipher con cuentas.
- `AddAuditEntries` (`T-11.04`, 2026-12-10) crea `audit_entries` (`Id`, `HouseholdId`, `OccurredAtUtc` en ticks UTC para filtrar y ordenar en SQLite, `UserId`, `EntityType`, `EntityId`, `EntityName`, `Action`, `Changes` en JSON) con índices (`HouseholdId`, `OccurredAtUtc`) y (`EntityType`, `EntityId`). Es aditiva. Los registros no heredan de `Entity`: no se editan ni se borran desde la aplicación y no guardan contraseñas ni hashes.

## 11. Respaldo

- Base: API de respaldo en línea de SQLite (`BackupDatabase` de Microsoft.Data.Sqlite) hacia una carpeta elegida por el usuario; el archivo resultante queda cifrado.
- Fotos: copia incremental de la carpeta (ya cifradas).
- Respaldo manual desde el MVP; automático y con restauración probada en la fase de seguridad (F11).
- Implementado en `T-11.02` (2026-12-10): `BackupArchive` y `BackupService` (documento 10, sección 4). Se guarda la base completa en cada respaldo (no incremental) dentro de un .zip con fotos y manifiesto; se conservan 7.

## 12. Camino hacia PostgreSQL / nube

| Aspecto | SQLite hoy | PostgreSQL mañana |
|---|---|---|
| Proveedor EF Core | Sqlite | Npgsql |
| Búsqueda | FTS5 | `tsvector` y `pg_trgm` |
| JSON | texto JSON | `jsonb` |
| Cifrado | SQLCipher | Cifrado de disco, TLS y gestor de secretos |
| Fotos | carpeta local | Almacenamiento de objetos (MinIO, S3, Blob) |

Se mantiene el mismo modelo de dominio y las mismas migraciones lógicas; solo cambia Infrastructure.

**Implementado en T-15.03 (2026-12-11, ADR-026, documento 16):**

- **Contexto y esquema:** `PostgresAppDbContext` hereda el modelo de `AppDbContext` y tiene migraciones propias en `Persistence/Postgres/Migrations`:
  - `InitialPostgres`, generada con `dotnet ef migrations add ... --context PostgresAppDbContext`.
  - `AddCloudSupportTables`, escrita a mano, con las tablas `items_search`, `photo_blobs` y `app_settings`.
- **Búsqueda:** `items_search` guarda un `tsvector` con configuración `simple` y `unaccent`, con prefijo en cada palabra y todas obligatorias. `Fts5SearchService` elige el SQL según el proveedor (`PostgresItemSearch`).
- **Fotos:** `DatabasePhotoStorageService` las guarda en `photo_blobs`, cifradas con AES-GCM usando la clave de datos de la nube. Las rutas tienen el prefijo `db/`.
- **Tipos y conversiones:** los decimales siguen guardándose como texto y las fechas de auditoría como ticks, con las mismas conversiones que en SQLite. Así las dos bases son equivalentes para el migrador.
- **Migración entre bases:** `InventoryDataMigrator` copia de una base a otra, en cualquier sentido:
  - todas las tablas, en orden de dependencias y con `IgnoreQueryFilters`, en lotes de 500;
  - con contextos `IsBulkImport`, que no aplican roles, autoría ni auditoría;
  - las fotos, vueltas a cifrar con la clave de destino;
  - al final reconstruye el índice de búsqueda.

  Si la copia falla, vacía el destino. El origen no se toca.

## 13. Datos de prueba y rendimiento

Un generador de datos crea 1.000, 10.000 y 50.000 artículos con espacios y lotes realistas para medir búsquedas y plano (documento 11).

## 14. Documentos relacionados

03 Dominio · 06 Conectividad · 10 Seguridad · 11 Calidad
