# memory.md — Contexto del proyecto Inventario del Hogar

> Límite: 8.000 caracteres, excluido este encabezado. Mantener solo contexto vigente y verificable; registrar cambios significativos al final.

## 1. Propósito y repositorios

Inventario doméstico local-first para Windows: espacios jerárquicos, artículos y lotes, búsqueda, fotos, préstamos, avisos y plano 2D/3D. No hay app móvil ni API HTTP (ADR-024): el celular usa el bot de Telegram alojado en el proceso WPF. SQLite/SQLCipher y las fotos cifradas viven en la PC.

- `home-inventory-desktop`: Domain, Application, Infrastructure, Desktop, pruebas y documentación. Solución `HomeInventory.sln`.
- `home-inventory-mobile` se retiró el 2026-12-09 (copia local borrada; el remoto en GitHub no se tocó).
- Los hooks de T-0.10 no están versionados; no asumir que bloquean commits a `main`.

## 2. Arquitectura y reglas estables

`Domain` ← `Application` ← `Infrastructure`; `Desktop` consume Application y aloja la evaluación de alertas (`AlertEvaluationService`, al iniciar y cada hora) y el asistente. La PC no abre puertos. La tabla `refresh_tokens` se eliminó con la migración `RemoveRefreshTokens`.

- Sin MediatR, AutoMapper ni paquetes comerciales. Serilog solo en Desktop (aprobado, T-12.02). EF Core detrás de `IAppDbContext`, mapeo manual.
- Datos con `HouseholdId`, borrado lógico y `Version`; hora mediante `IClock` y UTC. Roles en la persistencia (`RolePolicy`) y auditoría en el mismo guardado (`AuditTrail`).
- SQLCipher/EF Core, FTS5, fotos AES-GCM, DPAPI para claves y PBKDF2 para contraseñas.
- Migraciones aditivas. La migración `AddWallPerimeterInitialization` usa `WallPerimeterInitialized` para no regenerar perímetros de habitaciones que el usuario dejó vacíos deliberadamente.
- Asistente opcional (F14) dentro del proceso WPF: Telegram por long polling y Gemini por HTTPS, sin puertos nuevos. Application define intenciones y puertos; Infrastructure implementa el gateway de Telegram (`getUpdates`, botones, fotos y audios, `getFile` y deduplicación en `telegram.lastsync.json`), el cliente de Gemini con esquemas JSON cerrados, validación local, dos llamadas simultáneas y reintentos, y DPAPI; Desktop aloja el ciclo de vida. Toda escritura se confirma en el chat; las fotos se reencodifican sin EXIF; de cada foto solo se guarda, cifrado, el recorte de cada artículo nuevo (T-14.12) y los audios se descartan.
- Documentación y textos en español; identificadores en inglés. Seguir `AGENTS.md` y `docs/14-reglas-agentes.md`.
- Modo nube (T-15.03, ADR-026): `IInventoryStore`; host del bot y alertas en `Infrastructure/Hosting`; `PostgresAppDbContext` con migraciones propias; `items_search`/`photo_blobs`/`app_settings`; clave de datos (Docker secret / DPAPI `data-location.dpapi`); en la nube la PC no hace polling (`Remote`) ni alertas; Postgres público solo TLS.
- UI: todo estilo/color sale de `Themes/` (doc 07 §8.1); claves idénticas en ambos temas. 3D: separación por anidamiento y por `Guid`, translúcidos al final.

## 3. Funcionalidad principal implementada en Desktop

- Casos de uso de espacios, categorías/campos dinámicos, artículos, lotes y movimientos (T-3.11: eliminar lotes y artículos con stock); búsqueda FTS5 con código de barras exacto; adjuntos, autenticación/cuentas, hogares y preferencias.
- Préstamos/devoluciones, alertas y notificaciones. Barra superior con paneles desplegables (`IPanelHost`, T-12.07): préstamos, avisos, configuración, cuenta y, desde T-12.08, «Artículos» (`ListItemsHandler`, filtros por estado y categoría) y Auditoría (solo administradores); flecha «subir» en la tabla.
- Plano principal único: habitaciones y objetos anidados se ven sin abrir subplanos. Búsqueda resalta el contenedor en 2D/3D.
- Paredes editables y persistentes, puertas y aberturas con historial; geometría 3D de habitaciones, culling según cámara y navegación por teclado/rueda.
- Editor 3D: arrastre X/Z, altura con `Mayús`, inspector en mm (solo dígitos, `Enter`/salida), giro Y, bloqueo e historial compartido. T-10.02: asas de tamaño por eje, sub muebles en dos clics, menú contextual y duplicado sin artículos; puertas/aberturas se ocultan con su pared (zócalo 12 cm). Sin marcadores de artículos 3D.
- F14 terminada (T-14.01 a T-14.15). `AssistantEndToEndTests` (T-14.07) prueba la cadena completa sin red: host real, `TelegramGateway` y `GeminiAssistantModel` sobre `HttpMessageHandler` falsos y base real; presupuestos y calibración en doc 07 §11.12. Hay seguridad DPAPI, lista blanca con código de 6 dígitos, límites (20/min, 200/día, 10 fotos/día, 10 audios/día), auditoría sin secretos, host tras el login y sección Asistente en `PreferencesWindow`. Alta por foto, texto y nota de voz (transcripción de hasta 1 minuto) con vista previa y datos opcionales; eliminar y mover con confirmación y borrado lógico; cantidad en la frase («2 leches»), `/vencimientos`, recetas priorizando lo que vence, resumen diario a las 9:00 (`AssistantDailySummary`) y avisos nuevos al instante en un solo mensaje (`AssistantNotificationDigest`, cursor por chat sin duplicados); foto recortada por artículo y «✏️ Cambiar nombre» en la vista previa; préstamos, consulta y devolución desde el chat (`/prestar`, `/prestamos`, `/devolver`); listas de varios artículos con lugar común o de cada uno. Telegram y Gemini por HTTP, sin SDK.

## 4. Validación del checkout

El 2026-12-09 se ejecutó desde `home-inventory-desktop`:

```powershell
dotnet test HomeInventory.sln -c Release -m:1
```

Tras corregir la prueba del resumen (2026-12-11, Release): 1.923 correctas (Domain 1.078, Desktop 845) con `-m:1`; Desktop corre en serie (WPF/Helix en paralelo fallaba). `.gitignore` (`data/`) excluye `src/HomeInventory.Desktop/Data`: un clon limpio no compila. SDK 10.0.402. `dotnet format --verify-no-changes` sigue fallando por CHARSET/ENDOFLINE en archivos antiguos, no en los nuevos.

## 5. Próximo trabajo (según `docs/13-planificacion.md`)

- F9: terminada (T-9.12: `EditorIntegrationTests`, pruebas integrales 2D/3D sobre la base real).
- F10: terminada (T-10.05, historial unificado). F12: T-12.01 a T-12.04 hechas; T-12.05 espera capturas y GIF del usuario (README listo). T-10.03, T-10.04, T-11.06 y T-15.01 se quitaron del plan (2026-12-10, decisión del usuario).
- F14 terminada. Pendiente del usuario: calibrar con Gemini y Telegram reales (doc 07 §11.12). Sin paquetes nuevos.
- F11 terminada (T-11.06 TOTP retirada). F5, F6 y F13 se retiraron (ADR-024).
- F15: T-15.02 quitada (2026-12-11, usuario); T-15.03 hecha, falta probarla con PostgreSQL real (sin Docker en esta PC); T-15.04 hecha (multihogar). Plan F15 completo; quedan T-12.05 (capturas del usuario) y la prueba real de la nube.

## 6. Historial de cambios

| Fecha | Actualización |
|---|---|
| 2026-10-14–12-04 | Base del producto (dominio, casos de uso, interfaz, plano 2D/3D) y T-9.06. |
| 2026-12-06–09 | F14: T-14.01 a T-14.06 y T-14.08 a T-14.12 (Telegram, Gemini `gemini-3.5-flash-lite`, foto/texto/voz, MIME por extensión, HTML, recortes cifrados). ADR-024 y migración `RemoveRefreshTokens`. T-12.06. |
| 2026-12-10 | T-10.02, T-3.11, T-12.07, T-9.12, T-14.13; F11 (`PhotoCipher`, `MasterKeyRotation`, `BackupService`, roles, auditoría, Dependabot); T-14.07, T-10.05; T-12.01 a T-12.04 (Serilog, `Strings.resx`, Velopack ADR-025) y T-12.08. |
| 2026-12-11 | T-12.09, T-14.14 (`AssistantNotificationDigest`), T-11.07 y T-14.15. |
| 2026-12-11 | T-15.03 (ADR-026, doc 16): modo nube con PostgreSQL y `HomeInventory.Server` en Docker; cambio local↔nube con `InventoryDataMigrator`; bot 24 h en el servidor. T-15.02 (PDF) quitada por el usuario. |
| 2026-12-11 | T-15.04: multihogar (`HouseholdSwitchService`, selector en login, «Hogares», eliminar lógico), `HouseholdIsolationTests`, legales en `docs/legal/`. Ajustes: bot por hogar (`households/<id>/assistant`; nube `household/<id>/`, un bot por hogar en el servidor), sin datos de ejemplo, cerrar sesión, aviso al cerrar, pestañas, cierre ordenado (`OnExit` colgaba la UI). |
| 2026-12-11 | T-14.16: horario de avisos del bot (`AssistantNotificationSchedule`). T-12.10: cierre sin congelar (`ServiceShutdown`). |
