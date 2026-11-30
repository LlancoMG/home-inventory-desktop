# memory.md — Contexto del proyecto Inventario del Hogar

> **REGLA:** Este archivo no puede superar **8.000 caracteres** (sin contar este encabezado). Si una actualización lo excede, condensar secciones antiguas antes de agregar información nueva. Solo se mantiene lo imprescindible para orientar al siguiente agente.

> **INSTRUCCIÓN:** Actualizar este archivo al completar cada tarea significativa (nueva función, refactor importante, decisión de arquitectura). Agregar una línea en "Historial de cambios" y actualizar la sección correspondiente.

---

## 1. Qué es y para qué

App de inventario doméstico (Windows + Android): espacios jerárquicos, lotes con vencimiento, FTS5, préstamos, avisos y plano 2D/3D. SQLite cifrada (SQLCipher); el móvil usa la API HTTP (Kestrel, Tailscale).

## 2. Repositorios

- `home-inventory-desktop`: Domain, Application, Infrastructure, Api, Desktop (WPF), tests y docs.
- `home-inventory-mobile`: app Android MAUI (DI, Shell, tema, Kiota).

## 3. Stack (todo gratuito)

.NET 10 · WPF · EF Core + SQLite/SQLCipher · Minimal APIs + OpenAPI · JWT Bearer · Serilog · FluentValidation · SkiaSharp · HelixToolkit.Wpf · xUnit + Coverlet. Prohibido: MediatR, AutoMapper, librerías de pago.

## 4. Arquitectura de capas

```
Domain ← Application ← Infrastructure
                     ← Api (Minimal API)
                     ← Desktop (WPF)
```

- **Domain:** entidades y reglas, sin dependencias externas.
- **Application:** casos de uso y puertos (`IAppDbContext`, `IClock`, `ICurrentUser`, `IPhotoService`, `IAccessTokenIssuer`).
- **Infrastructure:** EF Core + SQLite/SQLCipher, FTS5, fotos cifradas, DPAPI y PBKDF2.
- **Api:** Minimal API, OpenAPI, ProblemDetails, JWT, rate limiting y ETag/If-Match.
- **Desktop:** WPF, MVVM propio.

## 5. Entidades de dominio

`Space`, `Category`, `Item`, `StockLot`/`StockMovement`, `Attachment`, `Household`, `UserAccount`/`UserPreference`/`RefreshToken`, `Contact`/`Loan` (vencido calculado), `Notification` (`Reopen`), `AlertSettings` (umbrales), `SpaceWall`/`SpaceDoor`, `SpaceLayoutService` y `Dimensions`/`Position3D`/`Quantity`. `Space` guarda su forma; `Entity`, `Version` y borrado lógico.

## 6. Casos de uso implementados (Application)

| Tarea | Contenido | Estado |
|---|---|---|
| T-2.01–T-2.08 | Base, espacios, categorías, artículos, stock, búsqueda FTS5, fotos y generador | OK |
| T-4.01–T-4.05 | Cuentas PBKDF2, hogar, sesión, autoría y preferencias | OK |
| T-5.02 | `CU-72 RefreshToken`: `AuthSessionService`, rotación y revocación | OK |
| T-5.03–T-5.06 | Endpoints de espacios, artículos, stock, búsqueda, préstamos y avisos; fotos multipart; Kestrel, JWT con DPAPI y bandeja; `ETag`/`If-Match` con 409 | OK |
| T-6.10 | `CU-25 LookupBarcode`: validación, Open Food Facts y caché (ADR-021) | OK |
| T-8.01 | `CU-50`–`CU-53`: contactos, préstamo, devolución y listado | OK |
| T-8.02 | Pantalla «Lo que presté» y devoluciones con `ListContacts`/`ListLendableLots` | OK |
| T-8.03 | `Notification` y su ciclo de vida: `CU-61`–`CU-64` y migración `AddNotifications` | OK |
| T-8.04 | `CU-60 EvaluateAlerts`: vencimiento, stock, garantía y préstamos; deduplicación, resolución y reapertura | OK |
| T-8.05 | `BackgroundService` con `PeriodicTimer`: arranque y cada hora | OK |
| T-8.06 | `CU-65`: `AlertSettings` por hogar y prioridad artículo → categoría → hogar | OK |
| T-8.07 | Centro de notificaciones de escritorio: campana, contador y acciones sobre `CU-61` a `CU-64` | OK |
| T-8.08 | Avisos `ChangedByOther` para el resto del hogar desde las mutaciones de artículos y stock | OK |
| T-8.09 | Préstamos y avisos en móvil con Shell y tests | OK |
| T-9.01–T-9.11 | Vista 3D y fases 1–5 del rediseño: selección compartida, tabla plana, jerarquía editable, herramientas 2D, cámara 3D, paredes/puertas persistentes y corte por cámara | OK |

## 7. Infraestructura implementada

- **AppDbContext:** EF Core + SQLite/SQLCipher, filtros por `HouseholdId`, borrado lógico y concurrencia por `Version`.
- **Migraciones:** 13 aditivas (base, FTS5, fotos, cuentas, hogares, preferencias, formas, contactos, préstamos, avisos, alertas y huecos).
- **Datos:** `SystemCategorySeeder`, `Fts5SearchService`, `PhotoProcessor`, `EncryptedPhotoStorageService` y `TestDataGenerator`.
- **Seguridad:** `MasterKeyManager` (DPAPI), `Pbkdf2PasswordHasher` y bloqueo de 5 intentos/15 min.
- **Api:** JWT y rate limiting; endpoints de espacios, artículos, stock, fotos, códigos, préstamos y avisos. `HttpCurrentUser`, `HouseholdAccessFilter`, `ItemSearchIndexer`, `OpenFoodFacts`/`CachedBarcodeLookup` y `AlertEvaluationBackgroundService`.
- **Concurrencia:** `GET` de espacio/artículo devuelve `ETag`; `PUT`/`move`/`DELETE` aceptan `If-Match`; `Concurrency.VersionMismatch` → 409.
- **Red:** Tailscale Serve termina HTTPS en 443 → `127.0.0.1:5080` (firewall bloquea 5080); acceso 15 min y refresco 30 días.
- **Desktop:** login y preferencias; plano 2D en cm con figuras, imanes, anidamiento, arrastre, resaltado y deshacer/rehacer; préstamos y avisos en ventana y bandeja propias. Vista 3D alternable con selección compartida, vuelo, marcadores, cámara con botón izquierdo, WASD/Q/E y F, sin ejes ni ViewCube. El árbol no se muestra; la tabla lista subespacios y lotes. La paleta crea espacios arrastrando o con clics (nombre al soltar), puertas y paredes encadenadas con dirección recta e imán; Esc o cambiar de herramienta cancela. Un contorno cerrado de paredes crea una habitación con esas paredes. En 3D no hay techo y las caras laterales cercanas de las habitaciones se ocultan según la cámara; el piso siempre se ve. El borrado se deshace con Ctrl+Z.
- **Desktop host:** `ApiHostService` (puerto `HOMEINVENTORY_API_PORT`), `JwtSigningKeyProvider` con DPAPI, `TrayIconService` y `MainWindow`.

## 8. Tests y cobertura

Proyectos: `Domain` (557), `Api` (73) y `Desktop` (514). **Total: 1.144.**
Móvil: 381 pruebas, ~95 % líneas / 82 % ramas, 0 errores.
- Préstamos y avisos casi 100 %; `EvaluateAlerts` 98,3 %. Plano: handlers 90–98 %.
- `Scene3D*` 96-100 %; `Scene3DWallCulling` 100 %; tabla y selección 86-100 %.
- Paredes/puertas: dominio 86–100 %, cálculo 97,3 %, dibujo 2D 95 % y 3D 96,6 %; historial 100 %. Herramienta Paredes y geometría de figuras >80 %.
- SQLite real, reloj falso y `TestServer`; CI publica `openapi.json` y cobertura.

## 9. Próximas tareas

T-9.06 (rendimiento 3D) y T-9.12 (fase 6).

## 10. Decisiones clave y restricciones

- Sin patrón repositorio (EF Core tras `IAppDbContext`); `ISearchService` desacoplado y FTS5 indexado al guardar.
- Fotos cifradas en filesystem (AES-256-GCM); códigos de barras vía Open Food Facts con caché (ADR-021).
- MVVM propio, SQLCipher, DPAPI y JWT; `LoginHandler` sin Identity.
- `If-Match` opcional para clientes antiguos. Una tarea a la vez y commits en español.
- El agente puede instalar el APK (permiso 2026-11-15); la comprobación visual es del usuario. Sin paquetes de pago.
- Plano en cm. Móvil: MAUI, Shell de 5 pestañas, Kiota y `SecureStorage`.

## 11. Historial de cambios

| Fecha | Qué se hizo |
|---|---|
| 2026-10-14–11-23 | F0–F9, API, MAUI, préstamos/avisos, HelixToolkit, selección compartida, tabla plana, reparentado, paleta 2D, cámara 3D y paredes/puertas; correcciones de avisos, doble clic, Q/E, puertas y creación de espacios. |
| 2026-11-25 | Corte automático de paredes cercanas según la cámara, piso visible y sin techo; 1.112. |
| 2026-11-27 | Herramienta Paredes con snap/medidas y corte 3D en todas las figuras; 1.133. |
| 2026-11-30 | Paredes encadenadas, Esc/cambio de herramienta cancela, dirección recta con umbral de 2 cuadrículas, espacios por arrastre/polígono con nombre y contorno cerrado que crea habitación; 1.144. |
