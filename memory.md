# memory.md — Contexto del proyecto Inventario del Hogar

> **REGLA:** Este archivo no puede superar **8.000 caracteres** (sin contar este encabezado). Si una actualización lo excede, condensar secciones antiguas antes de agregar información nueva. Eliminar detalles de implementación ya superados. Solo se mantiene lo imprescindible para orientar al siguiente agente.

> **INSTRUCCIÓN:** Actualizar este archivo al completar cada tarea significativa (nueva función, refactor importante, decisión de arquitectura). Agregar una línea en "Historial de cambios" y actualizar la sección correspondiente.

---

## 1. Qué es y para qué

App de inventario doméstico para Windows + Android. Permite organizar objetos en un árbol de espacios (Casa → Habitación → Mueble → Estante → Caja), gestionar lotes de stock con vencimiento, hacer búsquedas de texto completo, controlar préstamos y recibir notificaciones. Plano 2D editable y vista 3D planificados. Datos locales en SQLite cifrada (AES-256, SQLCipher). El móvil se conecta al escritorio vía API HTTP (Kestrel embebido, Tailscale).

---

## 2. Estructura de repositorios

| Repo | Qué contiene |
|---|---|
| `home-inventory-desktop` | Domain, Application, Infrastructure, Api, Desktop (WPF), tests, docs |
| `home-inventory-mobile` | App Android (MAUI) — aún vacío, solo README |

Ruta de docs en desktop: `docs/` (documentos 00 al 15).

---

## 3. Stack tecnológico (todo gratuito)

.NET 10 LTS · C# · WPF + CommunityToolkit.Mvvm · EF Core 10 + SQLite/SQLCipher · Minimal APIs (ASP.NET Core) · Serilog · FluentValidation · SkiaSharp (fotos) · HelixToolkit.Wpf (3D) · xUnit + Coverlet. **Prohibido:** MediatR, AutoMapper, FluentAssertions 8+, librerías de pago.

---

## 4. Arquitectura de capas

```
Domain ← Application ← Infrastructure
                     ← Api (Minimal API)
                     ← Desktop (WPF)
```

- **Domain** (`HomeInventory.Domain`): entidades, reglas de negocio, sin dependencias externas.
- **Application** (`HomeInventory.Application`): casos de uso, puertos (`IAppDbContext`, `IClock`, `ICurrentUser`, `IPhotoService`).
- **Infrastructure** (`HomeInventory.Infrastructure`): EF Core + SQLite/SQLCipher, FTS5, almacenamiento de fotos (SkiaSharp), DPAPI para la clave.
- **Api** (`HomeInventory.Api`): Minimal API, JWT, OpenAPI.
- **Desktop** (`HomeInventory.Desktop`): WPF, MVVM.

---

## 5. Entidades de dominio implementadas

| Entidad | Proyecto | Estado |
|---|---|---|
| `Entity` (base), `IClock` | Domain/Common | ✅ |
| `Space`, `SpaceType` | Domain/Spaces | ✅ |
| `Category`, `CategoryField` | Domain/Catalog | ✅ |
| `Item`, `ItemCreation` | Domain/Items | ✅ |
| `StockLot`, `StockMovement`, `StockLotStatus` | Domain/Stock | ✅ |
| `SpaceLayoutService` | Domain/Spaces | ✅ |
| `Dimensions`, `Position3D`, `Quantity` | Domain/Common/ValueObjects | ✅ |
| `Attachment`, `AttachmentOwnerType` | Domain/Attachments | ✅ |

---

## 6. Casos de uso implementados (Application)

| Tarea | CU | Estado |
|---|---|---|
| T-2.01 | Base: `Result`, `Error`, `ICurrentUser`, `IClock`, `IAppDbContext` | ✅ |
| T-2.02 | Espacios CU-01 a CU-07 | ✅ |
| T-2.03 | Categorías CU-10 a CU-13 | ✅ |
| T-2.04 | Artículos CU-20 a CU-23 | ✅ |
| T-2.05 | Stock CU-30 a CU-35 | ✅ |
| T-2.06 | Búsqueda CU-40 (FTS5 + filtros + ruta jerárquica) | ✅ |
| T-2.07 | Fotos CU-24 (almacenamiento cifrado, redimensionado, miniaturas, descarga) | ✅ |
| T-2.08 | Generador de datos de prueba (1k, 10k y 50k artículos con árbol de espacios y FTS5) | ✅ |

---

## 7. Infraestructura implementada

- **AppDbContext**: EF Core + SQLite/SQLCipher, filtros globales por `HouseholdId` y eliminación lógica, concurrencia por `Version`.
- **Migraciones**: `InitialCreate`, `AddItemsSearchFts5` (FTS5), `AddAttachmentsTable` (fotos).
- **SystemCategorySeeder**: 7 categorías del sistema con campos, idempotente.
- **MasterKeyManager**: clave 256 bits protegida con DPAPI, export/import de clave de recuperación.
- **Fts5SearchService**: implementa `ISearchService` con prefijos y ranking BM25 en `items_search`.
- **PhotoProcessor**: redimensionado (máx 1600 px) y miniaturas (256 px) con SkiaSharp.
- **EncryptedPhotoStorageService**: cifrado AES-256-GCM de fotos y miniaturas en disco, descifrado en memoria.
- **TestDataGenerator**: generador batch optimizado de 1.000, 10.000 y 50.000 artículos con jerarquía de espacios, lotes con vencimientos e indexación FTS5.

---

## 8. Tests — cobertura global

Proyecto de tests: `HomeInventory.Domain.Tests`. Estructura: `Domain/`, `Application/{Spaces,Categories,Items,Stock,Search,Attachments}/`, `Infrastructure/`.
- **Última corrida**: 173 pruebas, 0 errores. Cobertura Application: **~90 %**.
- Pruebas con SQLite en memoria (real), reloj falso (`TestClock`), imágenes reales con SkiaSharp y benchmarks de generación y búsqueda.

---

## 9. Próximas tareas (en orden)

| Tarea | Descripción | Prioridad |
|---|---|---|
| **T-3.01** | Ventana principal WPF con DI, tema oscuro/claro, zonas | M |
| **T-3.02** | Base MVVM: navegación, mensajería y diálogos | M |
| **T-3.03** | Panel izquierdo: árbol de espacios y filtros | M |

---

## 10. Decisiones clave y restricciones

- Sin patrón repositorio: se usa EF Core directamente detrás de `IAppDbContext`.
- `ISearchService` desacoplado de `IAppDbContext`; FTS5 se indexa desde Application al guardar.
- Fotos en filesystem, NO en la base; cifradas con AES-256-GCM, clave derivada de la clave maestra.
- Redimensionado máx 1600 px y miniatura 256 px con SkiaSharp.
- Inserción masiva de datos en batch de 500 items para no agotar memoria ni exceder límites SQLite.
- Una tarea a la vez; rama `tipo/T-X.XX-descripcion`; commits en español.
- Sin secretos, sin paquetes de pago, sin borrar tests ni migraciones.

---

## 11. Historial de cambios

| Fecha | Qué se hizo |
|---|---|
| 2026-10-14 | F0 completo (entorno, repos, CI, hooks). F1 completo (Domain, EF Core, migraciones, FTS5, DPAPI). F2 T-2.01 a T-2.05 (base de casos de uso, espacios, categorías, artículos, stock). |
| 2026-10-19 | T-2.06: Búsqueda CU-40 con FTS5, filtros de estado (LowStock/OutOfStock/ExpiringSoon), ruta jerárquica, ranking BM25. |
| 2026-10-28 | T-2.07: Fotos CU-24 completada (cifrado AES-256-GCM, SkiaSharp, migración AddAttachmentsTable). memory.md y regla 11 AGENTS.md creados. |
| 2026-10-28 | T-2.08: Generador de datos de prueba completado (TestDataGenerator para 1k/10k/50k artículos, árbol de espacios, lotes con vencimientos, indexación masiva FTS5, 173 tests verdes). F2 concluida. |
