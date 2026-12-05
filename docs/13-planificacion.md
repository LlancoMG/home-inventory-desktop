# 13 · Planificación y lista de tareas

*Proyecto Inventario del Hogar · Documento 13 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Cómo usar este documento

- Cada tarea tiene un **ID** (`T-fase.número`), una **estimación en horas** (incluye el tiempo de aprender lo necesario, porque no hay experiencia previa), una **prioridad** (M imprescindible, S importante, C deseable) y un **agente sugerido** (Claude, Copilot o Simple, según el documento 14).
- Se trabaja **una tarea por vez**, de arriba hacia abajo. Al terminarla (con pruebas y documentación) se marca la casilla y se agrega la fecha: `- [x] **T-1.01** ... (2026-11-03)`.
- Los agentes marcan las casillas solo después de cumplir la definición de terminado.

**Advertencia de estado (2026-12-04):** las tareas móviles T-6.x conservan sus marcas e informes históricos, pero el checkout disponible de `home-inventory-mobile` no contiene solución MAUI, código fuente, pruebas ni contrato OpenAPI versionados. T-0.10 también conserva su marca histórica, aunque este checkout no versiona la configuración de hooks mencionada por la tarea. Estos resultados no se pueden reproducir ahora. Recuperar/verificar los archivos y repetir las validaciones antes de considerar el hito M2 o la protección local como vigentes; no borrar el historial de tareas.

## 2. Resumen de fases

| Fase | Nombre | Horas | Hito |
|---|---|---|---|
| F0 | Preparación y aprendizaje | 39 | M1 |
| F1 | Dominio y datos | 47 | M1 |
| F2 | Casos de uso | 49 | M1 |
| F3 | Escritorio base | 61 | M1 |
| F4 | Cuentas y hogar | 23 | M2 |
| F5 | API y conectividad | 43 | M2 |
| F6 | Móvil Android (MVP) | 73 | M2 |
| F7 | Plano 2D | 48 | M3 |
| F8 | Préstamos y notificaciones | 50 | M3 |
| F9 | Vista 3D | 32 | M4 |
| F10 | Editor 3D | 34 | M4 |
| F11 | Seguridad y respaldo | 42 | M5 |
| F12 | Calidad, rendimiento y publicación | 30 | M5 |
| F13 | Móvil sin conexión | 68 | M6 |
| F14 | Inteligencia artificial (opcional) | 50 | — |
| F15 | Futuro (sin estimar) | — | — |

## 3. Hitos y calendario estimado

Los tiempos suponen que las horas indicadas (mínimo 2 y máximo 6) son **por semana**. Si fueran por día, el calendario se reduce unas 5 a 7 veces.

| Hito | Qué se logra | Horas acumuladas | Semanas a 2 h | Semanas a 4 h | Semanas a 6 h |
|---|---|---|---|---|---|
| M1 | Inventario funcional en la PC (árbol, artículos, lotes, fotos, búsqueda) | 196 | 98 | 49 | 33 |
| M2 | **PC + celular conectados** (cuentas, API, app móvil con escaneo y fotos) | 335 | 168 | 84 | 56 |
| M3 | Plano 2D editable, préstamos y notificaciones | 433 | 217 | 108 | 72 |
| M4 | Vista y editor 3D | 499 | 250 | 125 | 83 |
| M5 | Versión 1.0: segura, medida y con instalador | 571 | 286 | 143 | 95 |
| M6 | Celular sin conexión con resolución de conflictos | 639 | 320 | 160 | 107 |

Lectura honesta: es un proyecto grande para empezar de cero. A 4 horas por semana, el hito de PC y celular conectados llega en unos 19 meses. Para acortarlo se puede recortar el alcance (por ejemplo, posponer el plano 2D hasta después del móvil, como ya está ordenado) o aumentar las horas. Las estimaciones se recalibran al terminar F1 con el ritmo real.

## 4. Orden y dependencias

F0 → F1 → F2 → F3 → F4 → F5 → F6 → F7 → F8 → F9 → F10 → F11 → F12 → F13 → F14.

- F5 (API) necesita F4 (cuentas). F6 (móvil) necesita F5.
- F7 (plano) necesita F1 (servicio de diseño) y F3 (pantalla base).
- F9 y F10 reutilizan el servicio de diseño y la pila de deshacer de F7.
- Se priorizó llegar pronto a «PC + celular» (M2), como se pidió; el plano 2D viene justo después.

## 5. Fases y tareas

### F0 · Preparación y aprendizaje (39 h)

- [x] **T-0.01** Instalar entorno: Visual Studio Community (versión vigente) con cargas .NET de escritorio y MAUI, SDK de .NET 10, Android SDK, Git · 2 h · M · Simple (2026-10-14)
- [x] **T-0.02** Crear los dos repositorios privados, `.gitignore`, rama `main` y README inicial · 1 h · M · Simple (2026-10-14)
- [x] **T-0.03** Aprender C# básico (tipos, colecciones, LINQ, async/await, nulos) con Microsoft Learn; Claude como tutor · 12 h · M · Claude (2026-10-14)
- [x] **T-0.04** Aprender Git y GitHub: ramas, Pull Requests, commits convencionales · 3 h · M · Claude (2026-10-14)
- [x] **T-0.05** Mini-aplicación de práctica WPF con MVVM (lista de tareas) · 8 h · M · Claude (2026-10-14)
- [x] **T-0.06** Mini-aplicación de práctica con EF Core y SQLite · 5 h · M · Claude (2026-10-14)
- [x] **T-0.07** Crear la solución (`HomeInventory.sln`), proyectos, `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `.editorconfig` y analizadores · 3 h · M · Claude (2026-10-14)
- [x] **T-0.08** Copiar al repo `AGENTS.md`, `CLAUDE.md`, `copilot-instructions.md` y la carpeta `docs/` · 1 h · M · Simple (2026-10-14)
- [x] **T-0.09** CI mínima en GitHub Actions (compilar y probar) · 2 h · M · Claude (2026-10-14)
- [x] **T-0.10** Hooks locales con Husky.Net: bloquear commits a `main` y validar el formato de commits · 2 h · S · Claude (2026-10-14)

### F1 · Dominio y datos (47 h)

- [x] **T-1.01** Clase base `Entity` (Id Guid v7, hogar, auditoría, `Version`, eliminación lógica) e `IClock` · 3 h · M · Claude (2026-10-14)
- [x] **T-1.02** `Space`, `SpaceType` y reglas RN-01 y RN-02, con pruebas · 5 h · M · Claude (2026-10-14)
- [x] **T-1.03** `Category`, `CategoryField` e `Item` con validaciones · 4 h · M · Copilot (2026-10-14)
- [x] **T-1.04** `StockLot` y `StockMovement` con reglas RN-03 a RN-09, con pruebas · 6 h · M · Claude (2026-10-14)
- [x] **T-1.05** Objetos de valor `Dimensions`, `Position3D`, `Quantity` · 3 h · M · Copilot (2026-10-14)
- [x] **T-1.06** `SpaceLayoutService`: coordenadas locales a absolutas, con pruebas · 4 h · M · Claude (2026-10-14)
- [x] **T-1.07** `AppDbContext`, configuraciones de EF Core, SQLite, filtros globales (eliminados y hogar) y concurrencia por `Version` · 6 h · M · Claude (2026-10-14)
- [x] **T-1.08** Spike: SQLCipher con EF Core y comprobar que FTS5 funciona; decidir alternativa si no · 4 h · M · Claude (2026-10-14)
- [x] **T-1.09** Migración inicial y datos semilla (categorías y campos del sistema) · 3 h · M · Claude (2026-10-14)
- [x] **T-1.10** Gestor de clave de la base: generación, DPAPI y exportación de clave de recuperación · 4 h · M · Claude (2026-10-14)
- [x] **T-1.11** Búsqueda FTS5: tabla virtual, sincronización y consulta con ranking · 5 h · M · Claude (2026-10-14)

### F2 · Casos de uso (49 h)

- [x] **T-2.01** Base de aplicación: `Result`, `Error`, validación, `ICurrentUser`, `IAppDbContext` · 4 h · M · Claude (2026-10-14)
- [x] **T-2.02** Casos de uso de espacios CU-01 a CU-07 · 8 h · M · Claude (2026-10-14)
- [x] **T-2.03** Casos de uso de categorías CU-10 a CU-13 · 4 h · M · Copilot (2026-10-14)
- [x] **T-2.04** Casos de uso de artículos CU-20 a CU-23 (alta con primer lote) · 8 h · M · Claude (2026-10-14)
- [x] **T-2.05** Casos de uso de stock CU-30 a CU-35 (entrada, salida, ajuste, traslado, historial) · 8 h · M · Claude (2026-10-14)
- [x] **T-2.06** Búsqueda CU-40 con filtros y ruta de ubicación · 6 h · M · Claude (2026-10-19)
- [x] **T-2.07** Fotos: almacenamiento cifrado, redimensionado y miniaturas (CU-24) · 8 h · M · Claude (2026-10-28)
- [x] **T-2.08** Generador de datos de prueba (1.000, 10.000 y 50.000 artículos) · 3 h · S · Copilot (2026-10-28)

### F3 · Escritorio base (61 h)

- [x] **T-3.01** Ventana principal con host y DI, tema oscuro/claro y las zonas (barra superior, paneles laterales plegables, centro) · 8 h · M · Claude (2026-10-28)
- [x] **T-3.02** Base MVVM: navegación, mensajería y diálogos · 5 h · M · Claude (2026-10-28)
- [x] **T-3.03** Panel izquierdo: árbol de espacios y filtros · 8 h · M · Claude (2026-10-28)
- [x] **T-3.04** Buscador superior con lista de coincidencias y debounce · 6 h · M · Claude (2026-10-28)
- [x] **T-3.05** Panel derecho: detalle de artículo o espacio, foto y ruta de ubicación · 6 h · M · Copilot (2026-10-28)
- [x] **T-3.06** Formulario de alta y edición de artículo con campos dinámicos por categoría · 10 h · M · Claude (2026-10-28)
- [x] **T-3.07** Gestión de espacios por formulario (crear, editar, mover, eliminar) · 6 h · M · Copilot (2026-10-28)
- [x] **T-3.08** Fotos: seleccionar o arrastrar archivo y visor · 4 h · M · Copilot (2026-10-28)
- [x] **T-3.09** Lotes y ajustes de stock desde la interfaz · 5 h · M · Copilot (2026-10-28)
- [x] **T-3.10** Atajos de teclado, estados vacíos y mensajes de error · 3 h · S · Simple (2026-10-28)

> F3 completada (2026-10-28): los formularios de artículo y espacio incluyen campos dinámicos, edición y traslado de espacios, y fotos con arrastre y visor ampliado.

**Resultado de M1:** se puede usar la app en la PC para organizar y encontrar cosas.

### F4 · Cuentas y hogar (23 h)

- [x] **T-4.01** Identity: usuarios, hash de contraseña y bloqueo por intentos · 6 h · M · Claude (2026-10-28)
- [x] **T-4.02** Hogar y alta de hasta 5 cuentas (límite configurable) · 4 h · M · Claude (2026-10-28)
- [x] **T-4.03** Pantallas de inicio de sesión, registro y cambio de contraseña · 6 h · M · Copilot (2026-10-28)
- [x] **T-4.04** `ICurrentUser` real y autoría de cada cambio · 4 h · M · Claude (2026-10-28)
- [x] **T-4.05** Preferencias de usuario (tema, valores por defecto) · 3 h · S · Copilot (2026-10-28)

### F5 · API y conectividad (43 h)

- [x] **T-5.01** Proyecto `Api`: Minimal APIs, OpenAPI, `ProblemDetails` y versionado `/api/v1` · 5 h · M · Claude (2026-10-28)
- [x] **T-5.02** Autenticación JWT con token de refresco rotativo y limitación de tasa en `/auth` · 6 h · M · Claude (2026-10-28)
- [x] **T-5.03** Endpoints de espacios, artículos, stock, búsqueda, préstamos y notificaciones · 10 h · M · Claude (2026-11-15)
  - 2026-10-29: implementados espacios, categorías, artículos, búsqueda y stock con pruebas de integración.
  - 2026-11-15: completados préstamos (`GET /loans`, `POST /loans`, `POST /loans/{id}/return`) y notificaciones (`GET /notifications?onlyUnread=&since=`, `POST /notifications/{id}/read`) con pruebas de integración.
- [x] **T-5.04** Endpoints de fotos (subida, descarga y miniaturas) · 4 h · M · Claude (2026-10-30)
- [x] **T-5.05** Hospedar Kestrel dentro de la app de escritorio e icono en la bandeja del sistema · 5 h · M · Claude (2026-10-30)
- [x] **T-5.06** Concurrencia con `ETag` y `If-Match` (409 en conflicto) · 3 h · M · Claude (2026-10-30)
- [x] **T-5.07** Guía y prueba de Tailscale, HTTPS y firewall (documentar en `docs/`) · 3 h · M · Claude (2026-10-30)
- [x] **T-5.08** Pruebas de integración de la API con `WebApplicationFactory` · 5 h · M · Claude (2026-10-30)
- [x] **T-5.09** Exportar `openapi.json` en la CI como artefacto · 2 h · M · Simple (2026-10-31)

### F6 · Móvil Android MVP (73 h)

- [x] **T-6.01** Spike: MAUI en Android con un celular real; decidir si se mantiene o se usa el plan B (ADR) · 5 h · M · Claude (2026-11-01)
  - 2026-11-01: APK firmado instalado y ejecutado en un moto g32 real; la UI renderiza y responde. Se mantiene MAUI (ADR-018) y no se activa el plan B.
- [x] **T-6.02** Estructura del repo móvil, DI, Shell y tema oscuro · 5 h · M · Claude (2026-11-01)
  - Solución `HomeInventory.Mobile.sln`, DI, Shell de 3 pestañas y tema oscuro persistente; 6 pruebas y validación en un moto g32.
- [x] **T-6.03** Cliente de la API generado desde OpenAPI y manejo de «PC no disponible» · 6 h · M · Claude (2026-11-01)
  - Kiota + `Microsoft.Kiota.Bundle` + `Microsoft.Extensions.Http.Resilience`; `ApiConnectionService` traduce los fallos de red y Ajustes ofrece «Reintentar». 30 pruebas y 100 % de cobertura propia.
- [x] **T-6.04** Pantalla de conexión, inicio de sesión y `SecureStorage` · 6 h · M · Claude (2026-11-01)
  - `AuthService` con refresh a 30 s, `SecureStorageSessionStore`, `ApiAuthenticationProvider`, pantalla de conexión modal y ajustes de servidor; 104 pruebas y 95,48 % de cobertura propia.
  - Verificado en el moto g32 (2026-11-02) con la API en la LAN: arranque sin sesión, conexión válida e inválida, login correcto e incorrecto, persistencia tras cerrar la app, ajustes con sesión, cambio de servidor y cierre de sesión. Se corrigió que «Sesión cerrada.» siguiera visible al volver a iniciar sesión; la suite móvil queda en 127 pruebas y 95,17 % de cobertura propia.
- [x] **T-6.05** Buscador y detalle de artículo · 8 h · M · Copilot (2026-11-02)
  - `SearchViewModel` con cancelación, estados y navegación; `ItemDetailViewModel` con ubicación, datos y lotes; `ItemCatalogFormatter` para unidades, cantidades, fechas y estados.
  - 127 pruebas y 95,17 % de cobertura propia; clases nuevas ≥ 80 %; build 0/0 y `dotnet format` limpio.
  - Verificado en el moto g32 (2026-11-02) contra la API en la LAN: búsqueda de «fideos» con 1 resultado y detalle completo (ubicación, categoría, marca, descripción, código de barras, unidad y lote con vencimiento y estado), «No encontramos artículos.» y «No se pudo buscar…» con el servidor detenido, recuperado al reiniciarlo.
- [x] **T-6.06** Espacios: árbol o lista y contenido · 6 h · M · Copilot (2026-11-03)
- [x] **T-6.07** Alta y edición de artículo con campos dinámicos · 10 h · M · Claude (2026-11-06)
  - `ItemEditorViewModel` y `ItemEditorPage` con ruta `item-editor`: alta desde Buscar («+ Nuevo») y Espacios («Nuevo aquí»), edición desde el detalle («Editar artículo»), espacio preseleccionado con `spaceId` y categoría fija en edición.
  - Campos dinámicos con `ItemEditorFieldRow` y normalización de `extraData` en `ItemExtraDataBuilder`; `PUT` con `If-Match` y conservación de notas, etiquetas, precio, garantía, serie y aviso de vencimiento.
  - 225 pruebas y 95,33 % de cobertura propia (`ItemEditorViewModel` 89,09 %, clases nuevas auxiliares 100 %); build 0/0 y `dotnet format` limpio; `TryParseDecimal` con `NumberStyles.Float` y `EntryHandler` con `NumberFlagDecimal` para cantidades decimales.
  - Verificado en el moto g32 (2026-11-06): alta de «Arroz integral» con 2,5 u y cuatro campos dinámicos, detalle con lote, validación de nombre, edición con recarga (versión 2), conflicto 409 por `If-Match`, error con el servidor detenido y recuperación (versión 5), y «Nuevo aquí» con espacio preseleccionado.
- [x] **T-6.08** Fotos con cámara y galería · 5 h · M · Copilot (2026-11-06)
  - `IPhotoPicker`/`MauiPhotoPicker` con `MediaPicker` (cámara y galería) y `IItemPhotoUploader`/`ItemPhotoUploader` que envía `multipart/form-data` a `POST /api/v1/attachments` con `ownerType=item` e `isPrimary=true`.
  - Sección «Foto» en el detalle con «Hacer foto», «Elegir de galería», vista previa y mensajes en `ItemPhotoMessages`; permisos de Android (`CAMERA`, almacenamiento con `maxSdkVersion=32` y `<queries>` de `IMAGE_CAPTURE`).
  - Alcance acordado: solo subir y previsualizar; la foto no se recupera al reabrir el artículo porque la API no lista adjuntos, lo que queda para `T-13.05`.
  - 25 pruebas nuevas (250 en total, 0 errores) y 95,51 % de cobertura propia (`ItemPhotoUploader` 100 %, `ItemDetailViewModel` 100 %, `UploadPhotoAsync` 88,88 %); build 0/0 y `dotnet format` limpio.
  - Comprobación manual en el teléfono pendiente a cargo del usuario.
- [x] **T-6.09** Escaneo de códigos de barras · 6 h · S · Claude (2026-11-06)
  - `ZXing.Net.Maui.Controls` 0.10.4 (MIT, ADR-020), `UseBarcodeReader()`, página modal `BarcodeScanPage` y servicio `IBarcodeScanner`/`MauiBarcodeScanner` con permiso `CAMERA` y estados de éxito, cancelación, permiso denegado, no disponible y fallo.
  - «Escanear» en el formulario rellena el código de barras; «Escanear» en Buscar busca el artículo por el código leído y, si no existe, muestra «No encontramos ningún artículo con el código «{código}».».
  - `SearchItemsHandler` resuelve el código por coincidencia exacta en `items` y lo combina con FTS5 sin duplicados ni cambios en el contrato; así encuentra artículos antiguos sin reindexar.
  - 22 pruebas móviles nuevas (272 en total) y 4 de escritorio en `SearchItemsTests` (284 en `Domain.Tests`); 95,74 % de cobertura móvil propia (`ScanAsync` y `ScanBarcodeAsync` 100 %); build Android 0/0 y `dotnet format` limpio.
  - Comprobación manual en el teléfono pendiente a cargo del usuario.
- [x] **T-6.10** Autocompletado con Open Food Facts (endpoint del servidor con caché) · 5 h · S · Claude (2026-11-07)
  - `GET /api/v1/lookup/barcode/{code}` autenticado con `LookupBarcodeHandler` (6–14 dígitos ASCII), `OpenFoodFactsBarcodeLookup` (10 s, User-Agent propio) y `CachedBarcodeLookup` (24 h aciertos, 1 h no encontrados, 500 entradas, sin migración ni paquetes; ADR-021). 400/404/503 con `ErrorType.Unavailable`.
  - Contrato regenerado con `scripts/export-openapi.ps1`, copiado a `contract/openapi.json` y cliente Kiota actualizado.
  - En el editor móvil, el escaneo autocompleta nombre y marca si están vacíos y muestra la imagen del producto; los fallos se informan sin bloquear el formulario (`IsLookingUp`, `lookup_not_found`, `lookup_failed`).
  - Pruebas: 37 nuevas de escritorio (426 en total: 311 `Domain`, 57 `Api`, 58 `Desktop`) y 7 móviles (279 en total); cobertura de los archivos nuevos ≥ 85 % y 95,63 % móvil propio (`LookupBarcodeAsync` 86,84 %, `ScanBarcodeAsync` 100 %). Build 0/0 y `dotnet format` limpio.
  - Comprobado en el teléfono el 2026-11-08: producto conocido (nombre, marca e imagen), código desconocido y fallo de red; los valores escritos a mano no se sobrescriben.
  - Ajuste posterior (2026-11-08): al crear un artículo se muestra «Artículo guardado correctamente.» con un botón «Aceptar» que vuelve a Buscar (`//search`) y limpia la pila de navegación; la edición sigue volviendo al detalle. `IsSaved`, `AcceptCommand` y `AppRoutes.Home`; 3 pruebas nuevas (282 móviles) y 95,66 % de cobertura propia (`AcceptAsync` y `ShowSaved` 100 %). Build Android 0/0 y `dotnet format` limpio.
- [x] **T-6.11** Ajuste de stock y traslado de lotes · 5 h · M · Copilot (2026-11-08)
  - En el detalle, cada lote muestra «Ajustar» y «Trasladar». Ambas acciones abren la ruta `stock-lot` con el identificador del lote, el modo, la cantidad actual, el espacio de origen y una etiqueta legible.
  - `StockLotViewModel` valida antes de llamar a la API: ajuste con cantidad ≥ 0 y traslado con cantidad > 0 que no supere la del lote, destino obligatorio y distinto del origen. Usa `POST /api/v1/stock-lots/{id}/adjust` y `/transfer` de los builders Kiota ya generados.
  - El modo traslado carga `GET /api/v1/spaces/tree`, aplana el árbol con `SpaceOptionBuilder` y excluye el espacio actual. Los errores se separan en `invalid_request`, `lot_not_found`, `save_failed`, `load_failed` y `no_destinations`; al volver, el detalle se recarga en `OnAppearing`.
  - Sin paquetes nuevos ni cambios de contrato. 28 pruebas nuevas (310 móviles, 0 errores) y 95,96 % de cobertura propia: `StockLotViewModel` 100 % de líneas y 80 % de ramas, `ItemLotRow` 96,77 %. Build Android 0/0 y `dotnet format` limpio.
  - Comprobado en el teléfono el 2026-11-08: ajuste de cantidad y traslado total y parcial a otro espacio; el detalle refleja los cambios al volver.
- [x] **T-6.12** Pruebas de ViewModels, CI móvil y APK firmado · 6 h · M · Claude (2026-11-08)
  - Se cerraron los huecos de cobertura de ViewModels: `ReadExtraValue` con texto, booleano, número, nulo y objetos de Kiota; campos sin clave; artículos sin `extraData`; `Subtitle`, `UnitOption.ToString`, `ItemLotRow.SpaceId`, getters de comandos y ramas de `ItemEditorFieldRow`.
  - 19 pruebas nuevas (329 móviles, 0 errores) y 96,59 % de cobertura propia de líneas / 84,31 % de ramas. `SearchViewModel`, `ItemEditorFieldRow`, `UnitOption` e `ItemLotRow` al 100 % de líneas; build Android 0 errores y `dotnet format` limpio.
  - `.github/workflows/ci.yml`: restore, `dotnet format --verify-no-changes`, pruebas con cobertura, build Android Debug y artefactos de cobertura y APK. Usa .NET 10, Java 17 y `maui-android`.
  - `.github/workflows/android-release.yml`: se ejecuta con etiquetas `v*` o manualmente; restaura el keystore desde `ANDROID_KEYSTORE_BASE64`, exige los secretos de firma y publica APK/AAB firmados. El `.csproj` activa `AndroidKeyStore` solo cuando recibe `AndroidSigningKeyStore`; no se versionan credenciales.
  - Firma validada localmente con un keystore temporal: `dotnet publish -c Release` generó APK y AAB firmados y `jarsigner -verify` terminó correctamente. Documentado en `docs/08-movil.md` §3.13 y `README.md`.
  - Ajuste posterior (2026-11-08): el alta permite tomar o elegir una foto, mostrar su vista previa y subirla después de crear el artículo. Si la subida falla, el artículo se conserva y se invita a añadir la foto desde el detalle. 14 pruebas nuevas (343 móviles) y cobertura completa de las líneas nuevas.
  - Ajuste posterior (2026-11-08): el detalle del artículo expone `primaryAttachmentId` (foto principal o la primera disponible) y la edición previsualiza la foto existente; en edición se ocultan los botones de foto y se indica que se cambia desde el detalle. 2 pruebas móviles nuevas (345 en total) y 4 de escritorio; cobertura móvil 96,46 % de líneas / 84,62 % de ramas. Contrato OpenAPI y cliente Kiota regenerados.
  - Ajuste posterior (2026-11-08): al abrir el detalle de un artículo con foto, se descarga y muestra su foto principal; un fallo de descarga no oculta los datos ni los lotes. 2 pruebas móviles nuevas (347 en total); cobertura móvil 96,41 % de líneas / 84,64 % de ramas. APK reinstalado en el moto g32.

**Resultado de M2:** carga y consulta desde el celular conectado a la PC.

### F7 · Plano 2D (48 h)

- [x] **T-7.01** Lienzo 2D con zoom, desplazamiento, cuadrícula y escala en centímetros · 8 h · M · Claude (2026-11-08)
- [x] **T-7.02** Dibujo de espacios por nivel, con colores y etiquetas · 8 h · M · Claude (2026-11-10)
- [x] **T-7.03** Selección y arrastre con mouse e imanes a la cuadrícula · 8 h · M · Claude (2026-11-10)
- [x] **T-7.04** Redimensionar y rotar con tiradores · 6 h · M · Claude (2026-11-10)
- [x] **T-7.05** Navegación jerárquica (doble clic) y migas de pan · 4 h · M · Copilot (2026-11-10)
- [x] **T-7.06** Mover artículos entre espacios arrastrando desde panel o plano · 6 h · M · Claude (2026-11-11)
- [x] **T-7.07** Resaltado del resultado de búsqueda en el plano · 3 h · M · Copilot (2026-11-11)
- [x] **T-7.08** Deshacer y rehacer (patrón Command) · 5 h · S · Claude (2026-11-11)
- [x] **T-7.09** Plano sin bordes redondeados y figuras por espacio (rectángulo, óvalo y polígono libre) · 6 h · M · Claude (2026-11-12)
- [x] **T-7.10** Unión de espacios por imán y alta con clic derecho en el plano · 4 h · S · Claude (2026-11-12)
- [x] **T-7.11** Espacios anidados en la vista general, contorno del padre, persistencia en centímetros y proporción al zoom · 6 h · M · Claude (2026-11-12)

### F8 · Préstamos y notificaciones (50 h)

- [x] **T-8.01** Contactos y préstamos: dominio y casos de uso CU-50 a CU-53 · 6 h · S · Claude (2026-11-12)
- [x] **T-8.02** Pantalla «Lo que presté» y devoluciones en el escritorio · 6 h · S · Copilot (2026-11-12)
- [x] **T-8.03** Entidad `Notification` y su ciclo de vida · 4 h · M · Claude (2026-11-12)
- [x] **T-8.04** Evaluador de alertas: vencimiento, stock bajo, garantía y préstamos · 8 h · M · Claude (2026-11-12)
- [x] **T-8.05** `BackgroundService` con `PeriodicTimer` y deduplicación · 4 h · M · Claude (2026-11-12)
- [x] **T-8.06** Configuración de umbrales por hogar, categoría y artículo (14 días por defecto) · 5 h · M · Claude (2026-11-14)
- [x] **T-8.07** Centro de notificaciones del escritorio (campana, lista, leer, posponer, descartar) · 6 h · M · Copilot (2026-11-14)
- [x] **T-8.08** Notificación de cambios hechos por otro usuario · 4 h · S · Claude (2026-11-14)
- [x] **T-8.09** Préstamos y notificaciones en la app móvil · 7 h · S · Claude (2026-11-15)

**Resultado de M3:** el plano está vivo y la app avisa de lo importante.

### F9 · Vista 3D (32 h)

- [x] **T-9.01** Spike de HelixToolkit.Wpf con .NET 10 (cajas, cámara, selección) · 4 h · M · Claude (2026-11-15)
- [x] **T-9.02** Escena 3D de espacios como cajas de colores desde el servicio de diseño · 8 h · M · Claude (2026-11-15)
- [x] **T-9.03** Cámara orbital, selección, resaltado de búsqueda y vuelo hasta el objeto · 8 h · M · Claude (2026-11-15)
- [x] **T-9.04** Alternar 2D y 3D en el área central · 4 h · M · Claude (2026-11-16)
- [x] **T-9.05** Marcadores de artículos dentro de contenedores · 4 h · C · Copilot (2026-11-16)
- [ ] **T-9.06** Rendimiento con 300 o más cajas · 4 h · S · Claude
- [x] **T-9.07** Rediseño, fase 1: árbol oculto, selección compartida 2D/3D, tabla plana de contenido y herramientas en la cabecera · 6 h · M · Claude (2026-11-16)
- [x] **T-9.08** Rediseño, fase 2: transformaciones jerárquicas, reparentado manual y desde el editor · 8 h · M · Claude (2026-11-17)
- [x] **T-9.09** Rediseño, fase 3: zoom sin recorte, WASD/QE y paleta de herramientas en 2D · 8 h · M · Claude (2026-11-18)
- [x] **T-9.10** Rediseño, fase 4: cámara 3D con botón izquierdo, WASD/QE y paredes posteriores sin ejes ni ViewCube · 6 h · M · Claude (2026-11-18)
- [x] **T-9.11** Rediseño, fase 5: paredes y puertas persistentes, migraciones aditivas y dibujo 2D/3D · 14 h · L · Claude (2026-11-18)
- [ ] **T-9.12** Rediseño, fase 6: pruebas integrales y estabilización del editor · 6 h · M · Claude

### F10 · Editor 3D (34 h)

- [x] **T-10.01** Mover espacios con el mouse sobre el plano de suelo (altura con tecla modificadora) · 10 h · S · Claude (2026-11-30)
- [ ] **T-10.02** Rotar y redimensionar con manipuladores · 8 h · S · Claude
- [ ] **T-10.03** Imanes, límites dentro del padre y colisiones simples · 8 h · S · Claude
- [ ] **T-10.04** Arrastrar artículos entre contenedores en 3D · 6 h · S · Claude
- [ ] **T-10.05** Deshacer y rehacer unificado entre 2D y 3D · 2 h · S · Claude

### F11 · Seguridad y respaldo (42 h)

- [ ] **T-11.01** Revisión del cifrado de fotos y rotación de clave · 6 h · S · Claude
- [ ] **T-11.02** Respaldos automáticos cifrados y restauración probada · 10 h · S · Claude
- [ ] **T-11.03** Roles: Administrador, Editor y Solo lectura · 8 h · C · Claude
- [ ] **T-11.04** Auditoría completa y visor · 8 h · C · Claude
- [ ] **T-11.05** Cabeceras de seguridad, revisión de dependencias vulnerables y Dependabot · 4 h · S · Copilot
- [ ] **T-11.06** Autenticación en dos pasos (TOTP), opcional · 6 h · C · Claude

### F12 · Calidad, rendimiento y publicación (30 h)

- [ ] **T-12.01** Mediciones con 10.000 y 50.000 artículos y optimizaciones · 8 h · S · Claude
- [ ] **T-12.02** Registros con Serilog y pantalla de errores · 4 h · S · Copilot
- [ ] **T-12.03** Accesibilidad y textos en archivos de recursos · 6 h · C · Copilot
- [ ] **T-12.04** Instalador y autoactualización (Velopack u otra alternativa) · 6 h · S · Claude
- [ ] **T-12.05** README con capturas y GIF, y revisión final de `docs/` · 6 h · C · Simple

**Resultado de M5:** versión 1.0 lista para el uso diario.

### F13 · Móvil sin conexión (68 h)

- [ ] **T-13.01** Diseño final del protocolo de sincronización (`ChangeLog`, versiones, tombstones) · 6 h · C · Claude
- [ ] **T-13.02** Servidor: `GET /sync/changes` y subida de cambios · 12 h · C · Claude
- [ ] **T-13.03** Móvil: base SQLite local y cola de salida · 14 h · C · Claude
- [ ] **T-13.04** Detección de conflictos y pantalla que pregunta al usuario · 14 h · C · Claude
- [ ] **T-13.05** Sincronización de fotos · 8 h · C · Claude
- [ ] **T-13.06** Pruebas de escenarios de conflicto · 10 h · C · Claude
- [ ] **T-13.07** Indicadores de estado de sincronización en la interfaz · 4 h · C · Copilot

### F14 · Inteligencia artificial, opcional (50 h)

Se empieza solo con la base sólida. Proveedor gratuito y privado: un modelo local (por ejemplo, Ollama en la PC) detrás de un puerto `IAssistantService`.

- [ ] **T-14.01** Puerto `IAssistantService` y proveedor local · 8 h · C · Claude
- [ ] **T-14.02** Búsqueda en lenguaje natural («dónde dejé el taladro») · 12 h · C · Claude
- [ ] **T-14.03** Sugerencia de categoría y campos a partir del nombre o la foto · 12 h · C · Claude
- [ ] **T-14.04** Reconocimiento de objetos por foto con un modelo local · 18 h · C · Claude

### F15 · Futuro (sin estimar)

- [ ] **T-15.01** Exportar e importar datos (CSV y JSON) · C
- [ ] **T-15.02** Reportes en PDF · C
- [ ] **T-15.03** Servidor `HomeInventory.Server` en Docker con PostgreSQL y nube · C
- [ ] **T-15.04** Multihogar y preparación para comercializar (documento 10, sección 5) · C
- [ ] **T-15.05** Vista 3D o 2D en el móvil · C

## 6. Riesgos y mitigaciones

| Riesgo | Probabilidad | Mitigación |
|---|---|---|
| Alcance enorme para empezar sin experiencia | Alta | F0 de aprendizaje, una tarea por vez, recalibrar horas tras F1, posponer F9 a F14 |
| SQLCipher sin FTS5 o con problemas de compatibilidad | Media | Spike T-1.08 antes de construir encima; alternativa con índice propio |
| MAUI inestable o difícil de depurar en Android | Media | Spike T-6.01, dispositivo real, plan B documentado |
| HelixToolkit con .NET 10 | Baja | T-9.01 a T-9.05 y T-9.10 superados: HelixToolkit.Wpf 3.1.2 compila, dibuja la escena del layout, anima la cámara, se embebe en el área central, muestra marcadores y navega con teclado en `net10.0-windows` |
| Perder la clave de cifrado = perder los datos | Media | Clave de recuperación exportable y respaldos probados |
| Dependencia de agentes sin entender el código | Media | Reglas del documento 14, informes por tarea y repasar cada cambio importante |
| Tailscale y plan gratuito con límites de usuarios | Baja | Verificar condiciones vigentes; alternativas en el documento 06 |

## 7. Registro de avance

| Fecha | Tarea | Horas reales | Notas |
|---|---|---|---|
| 2026-11-16 | T-9.07 | 6 h | Fase 1 del rediseño del editor: árbol oculto, selección compartida 2D/3D y tabla plana de contenido con arrastre. |
| 2026-11-17 | T-9.08 | 8 h | Fase 2: reparentado por arrastre y desde el editor, colocación automática sin solapes, descendientes solidarios y rotación de hijos con undo/redo agrupado. |
| 2026-11-18 | T-9.09 | 8 h | Fase 3: paleta de herramientas 2D, WASD/QE, ajuste a la ventana, zoom mínimo del 10 % y lienzo que incluye la rotación de los espacios. |
| 2026-11-18 | T-9.10 | 6 h | Fase 4: órbita con botón izquierdo, WASD/QE en 3D, sin ejes ni ViewCube y paredes traseras de referencia. |
| 2026-11-18 | T-9.11 | 14 h | Fase 5: paredes y puertas persistentes con migración aditiva, editor numérico y dibujo con huecos en 2D y 3D. |
| 2026-11-21 | Corrección | 3 h | Notificaciones visibles con texto ampliado y entidad afectada; cambio de enfoque con doble clic entre espacios; `Q`/`E` rotan la vista 2D y orbitan la cámara 3D; movimiento 3D continuo y suave con `WASD`/`Q`/`E`. |
| 2026-11-22 | Corrección | 4 h | Crear espacios ya no cambia de nivel; herramienta manual de puertas con vista previa válida/no válida, reutilización de paredes y recarga inmediata del plano. |
| 2026-11-23 | Corrección | 4 h | Se retira el editor de paredes y el perímetro de referencia; la herramienta Puerta elimina puertas con deshacer y rehacer, y las puertas se dibujan en 3D en todo el nivel. |
| 2026-11-25 | Corrección | 3 h | Vista 3D estilo Sims: las paredes cercanas se ocultan según la cámara real, el piso queda siempre visible y no se dibuja techo; el corte se actualiza al orbitar, con `WASD` o durante los vuelos. |
| 2026-11-27 | Corrección | 5 h | Herramienta Paredes con dos clics, vista previa, longitud/ángulo y unión automática a extremos o tramos; el corte 3D usa una prueba de interior y funciona en rectángulos, óvalos y polígonos cóncavos. |
| 2026-11-30 | Corrección | 4 h | Paredes encadenadas desde el último extremo con cancelación por `Esc` o cambio de herramienta, dirección recta pegajosa con umbral de dos cuadrículas, creación de espacios por arrastre o polígono con nombre al soltar, y contorno cerrado de paredes que genera una habitación con esas paredes. |
| 2026-11-30 | T-10.01 / Corrección | — | Arrastre 3D de espacios y muebles en X/Z, altura Y con `Mayús`, edición de medidas en el panel lateral (ancho, profundidad y altura en mm, proporciones, giro Y y bloqueo) y guardado de cambios; eliminación del parpadeo por caras coplanares y puertas visibles por ambos lados sin pared posterior. La cámara queda bajo navegación de teclado y rueda. Suite completa: 1.144 pruebas. |
| 2026-12-01 | Corrección | 3 h | Vista 3D estable: caras de habitación separadas de los bordes contiguos, solape entre paredes, piso, dintel y hoja, planos de cámara 5/100.000 cm y un solo recálculo del corte por encuadre. Las puertas sobre el borde de una habitación se dibujan solo como hoja, sin tramos grises ni dintel. Suite completa: 1.165 pruebas. |
| 2026-12-01 | Corrección | — | Herramienta Abertura: dos clics sobre una misma pared, hueco de altura de puerta sin hoja, dintel visible en 3D, persistencia aditiva y deshacer/rehacer; se conserva intacta la habitación. |
| 2026-12-04 | Corrección | 3 h | La búsqueda y la navegación quedan en el plano principal de la casa: se resalta en dorado el mueble contenedor sin abrir subplanos de habitación ni de mueble, en 2D y 3D; se retiran las migas, el botón «Subir», los atajos de subir y la navegación del árbol oculto, y crear/editar/eliminar recargan el plano principal sin cambiar de nivel. La suite Desktop ejecutada pasó 1.200 pruebas (558 Domain, 73 API y 569 Desktop). |

Al terminar cada fase se compara horas reales contra estimadas y se ajusta el calendario.

## 8. Documentos relacionados

01 Requisitos · 11 Calidad · 14 Reglas para agentes · 15 Registro de decisiones
