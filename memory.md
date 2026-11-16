# memory.md — Contexto del proyecto Inventario del Hogar

> **REGLA:** Este archivo no puede superar **8.000 caracteres** (sin contar este encabezado). Si una actualización lo excede, condensar secciones antiguas antes de agregar información nueva. Solo se mantiene lo imprescindible para orientar al siguiente agente.

> **INSTRUCCIÓN:** Actualizar este archivo al completar cada tarea significativa (nueva función, refactor importante, decisión de arquitectura). Agregar una línea en "Historial de cambios" y actualizar la sección correspondiente.

---

## 1. Qué es y para qué

App de inventario doméstico para Windows + Android. Árbol de espacios (Casa → Habitación → Mueble → Estante → Caja), lotes con vencimiento, búsqueda FTS5, préstamos y notificaciones. Plano 2D editable y vista 3D. Datos en SQLite cifrada (SQLCipher); el móvil usa la API HTTP (Kestrel, Tailscale).

## 2. Repositorios

| Repo | Contenido |
|---|---|
| `home-inventory-desktop` | Domain, Application, Infrastructure, Api, Desktop (WPF), tests, docs |
| `home-inventory-mobile` | App Android (MAUI): DI, Shell, tema, cliente Kiota y sesión |

## 3. Stack (todo gratuito)

.NET 10 · WPF · EF Core 10 + SQLite/SQLCipher · Minimal APIs + OpenAPI · JWT Bearer · Serilog · FluentValidation · SkiaSharp · HelixToolkit.Wpf · xUnit + Coverlet. Prohibido: MediatR, AutoMapper, FluentAssertions 8+, librerías de pago.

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

`Space`, `Category`, `Item`, `StockLot`/`StockMovement`, `Attachment`, `Household`, `UserAccount`/`UserPreference`/`RefreshToken`, `SpaceLayoutService` y los value objects `Dimensions`, `Position3D`, `Quantity`. `Space` guarda `ShapeKind`/`ShapePoints` (`SpaceShape`: rectángulo, óvalo o polígono normalizado). `Entity` aporta `Version`, autoría y borrado lógico.

## 6. Casos de uso implementados (Application)

| Tarea | Contenido | Estado |
|---|---|---|
| T-2.01–T-2.08 | Base, espacios, categorías, artículos, stock, búsqueda FTS5, fotos y generador | OK |
| T-4.01–T-4.05 | Cuentas PBKDF2, hogar, sesión, autoría y preferencias | OK |
| T-5.02 | `CU-72 RefreshToken`: `AuthSessionService`, rotación y revocación | OK |
| T-5.03 | Endpoints de espacios, categorías, artículos, stock y búsqueda | Parcial |
| T-5.04 | Fotos: multipart, descarga y miniatura | OK |
| T-5.05 | Host Kestrel, clave JWT con DPAPI y bandeja | OK |
| T-5.06 | `ETag`/`If-Match` en espacios y artículos; 409 por versión vieja | OK |
| T-6.10 | `CU-25 LookupBarcode`: validación, Open Food Facts y caché (ADR-021) | OK |

## 7. Infraestructura implementada

- **AppDbContext:** EF Core + SQLite/SQLCipher, filtros por `HouseholdId`, borrado lógico y concurrencia por `Version`.
- **Migraciones:** `InitialCreate`, `AddItemsSearchFts5`, `AddAttachmentsTable`, `AddUserAccounts`, `AddHouseholds`, `AddUserPreferences`, `AddRefreshTokens`, `AddSpaceShapes` (columnas aditivas; las filas sin figura se leen como rectángulo).
- **Datos:** `SystemCategorySeeder`, `Fts5SearchService`, `PhotoProcessor`, `EncryptedPhotoStorageService` y `TestDataGenerator`.
- **Seguridad:** `MasterKeyManager` (DPAPI), `Pbkdf2PasswordHasher` y bloqueo de 5 intentos/15 min.
- **Api:** `Add/UseHomeInventoryApi`, JWT Bearer con rate limiting, endpoints `/spaces`, `/categories`, `/items`, `/stock-lots`, `/attachments` y `/lookup/barcode`; `HttpCurrentUser`, `HouseholdAccessFilter`, `ItemSearchIndexer`. `OpenFoodFactsBarcodeLookup` y `CachedBarcodeLookup` (24 h/1 h, 500 entradas).
- **Concurrencia:** `GET` de espacio/artículo devuelve `ETag`; `PUT`/`move`/`DELETE` aceptan `If-Match`; `Concurrency.VersionMismatch` → 409.
- **Red:** Tailscale Serve termina HTTPS en 443 → `127.0.0.1:5080`; firewall bloquea 5080 (`docs/06` §6). Tokens: acceso 15 min; refresco 30 días, rotado/revocado.
- **Desktop:** login, preferencias, plano 2D con cuadrícula/escala en cm, figuras (rectángulo, óvalo y polígono), imanes a cuadrícula y vecinos, alta por clic derecho, tiradores, migas, anidamiento visible, contorno del padre, zoom proporcional, arrastre de artículos, resaltado de búsqueda y deshacer/rehacer.
- **Desktop host:** `ApiHostService` (puerto `HOMEINVENTORY_API_PORT`), `JwtSigningKeyProvider` con DPAPI, `TrayIconService` y `MainWindow`.

## 8. Tests y cobertura

Proyectos: `Domain` (338), `Api` (57) y `Desktop` (184). **Total: 579 de escritorio y 347 móviles, 0 errores.** Móvil: 96,41 % de líneas y 84,64 % de ramas.
- Código nuevo del plano: `PlanShapeGeometryBuilder`, `PlanSnapCalculator` y `PlanLayoutCalculator` al 100 %; `PlanSpaceViewModel` al 99,7 % y `MainViewModel` al 90,6 %.
- SQLite real, reloj falso y `TestServer`; la CI publica `openapi.json` y cobertura.

## 9. Próximas tareas (en orden)

| Tarea | Descripción | Prioridad |
|---|---|---|
| **T-8.01** | Contactos y préstamos: dominio y casos de uso CU-50 a CU-53 | S |
| **T-5.03 (resto)** | Préstamos y notificaciones; requieren F8 | M |

## 10. Decisiones clave y restricciones

- Sin patrón repositorio (EF Core tras `IAppDbContext`); `ISearchService` desacoplado y FTS5 indexado al guardar.
- Fotos cifradas en filesystem (AES-256-GCM); códigos de barras vía Open Food Facts con caché (ADR-021).
- MVVM propio, SQLCipher y DPAPI; `LoginHandler` reutilizado (sin Identity); clave JWT con DPAPI.
- `If-Match` opcional para no romper clientes antiguos. Una tarea a la vez, rama `tipo/T-X.XX-descripcion`, commits en español.
- El agente no prueba en el teléfono; valida con pruebas y build. Sin secretos, paquetes de pago ni borrado de tests/migraciones.
- Plano: medidas siempre en centímetros, sin reordenar ni convertir; las figuras se guardan normalizadas. Móvil: MAUI, Shell de 3 pestañas, Kiota (ADR-019), `SecureStorage`, búsqueda, espacios, alta/edición, fotos, ZXing (ADR-020) y lotes.

## 11. Historial de cambios

| Fecha | Qué se hizo |
|---|---|
| 2026-10-14–31 | F0–F3 y T-4/T-5.01–T-5.09: base, espacios, artículos, FTS5, fotos, WPF, cuentas, API, Kestrel/DPAPI, ETag, Tailscale y CI. |
| 2026-11-01–06 | T-6.01–T-6.09: MAUI, DI/Shell/tema, Kiota, conexión, login, SecureStorage, buscador, detalle, alta/edición, fotos y ZXing. |
| 2026-11-07/08 | T-6.10–T-6.12: Open Food Facts, lotes, CI y APK; 343 pruebas (96,50 %). Fotos móviles y detalle con `primaryAttachmentId`; 347 pruebas. |
| 2026-11-08–10 | T-7.01–T-7.05: cuadrícula, escala, paneo/zoom, colores, selección/arrastre con imanes, redimensionado/giro y migas; 137 pruebas Desktop (509 total). |
| 2026-11-11 | T-7.06–T-7.08: arrastre de artículos al plano, resaltado de búsqueda y deshacer/rehacer; 165 pruebas Desktop (537 total). |
| 2026-11-12 | T-7.09–T-7.11: plano sin bordes redondeados, figuras, imán a vecinos, alta por clic derecho, anidamiento y contorno del padre, persistencia en cm, zoom proporcional, lotes agotados ocultos; 184 pruebas Desktop (579 total). |
