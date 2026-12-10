# memory.md — Contexto del proyecto Inventario del Hogar

> Límite: 8.000 caracteres, excluido este encabezado. Mantener solo contexto vigente y verificable; registrar cambios significativos al final.

## 1. Propósito y repositorios

Inventario doméstico local-first para Windows: espacios jerárquicos, artículos y lotes, búsqueda, fotos, préstamos, avisos y plano 2D/3D. No hay app móvil ni API HTTP (ADR-024): el celular usa el bot de Telegram alojado en el proceso WPF. SQLite/SQLCipher y las fotos cifradas viven en la PC.

- `home-inventory-desktop`: Domain, Application, Infrastructure, Desktop, pruebas y documentación. Solución `HomeInventory.sln`.
- `home-inventory-mobile` se retiró el 2026-12-09 (copia local borrada; el remoto en GitHub no se tocó).
- T-0.10 registra hooks locales, pero no se encontró configuración de hooks versionada; no asumir que bloquean commits a `main`.

## 2. Arquitectura y reglas estables

`Domain` ← `Application` ← `Infrastructure`; `Desktop` consume Application y aloja la evaluación de alertas (`AlertEvaluationService`, al iniciar y cada hora) y el asistente. La PC no abre puertos. La tabla `refresh_tokens` se eliminó con la migración `RemoveRefreshTokens`.

- Sin MediatR, AutoMapper ni paquetes comerciales. EF Core detrás de `IAppDbContext`, mapeo manual.
- Datos con `HouseholdId`, borrado lógico y `Version`; hora mediante `IClock` y UTC.
- SQLCipher/EF Core, FTS5, fotos AES-GCM, DPAPI para claves y PBKDF2 para contraseñas.
- Migraciones aditivas. La migración `AddWallPerimeterInitialization` usa `WallPerimeterInitialized` para no regenerar perímetros de habitaciones que el usuario dejó vacíos deliberadamente.
- Asistente opcional (F14) dentro del proceso WPF: Telegram por long polling y Gemini por HTTPS, sin puertos nuevos. Application define intenciones y puertos; Infrastructure implementa el gateway de Telegram (`getUpdates`, botones, fotos y audios, `getFile` y deduplicación en `telegram.lastsync.json`), el cliente de Gemini con esquemas JSON cerrados, validación local, dos llamadas simultáneas y reintentos, y DPAPI; Desktop aloja el ciclo de vida. Toda escritura se confirma en el chat; las fotos se reencodifican sin EXIF; de cada foto solo se guarda, cifrado, el recorte de cada artículo nuevo (T-14.12) y los audios se descartan.
- Documentación y textos en español; identificadores en inglés. Seguir `AGENTS.md` y `docs/14-reglas-agentes.md`.
- UI: todo estilo/color sale de `Themes/` (doc 07 §8.1); claves idénticas en ambos temas. 3D: separación por anidamiento y por `Guid`, translúcidos al final.

## 3. Funcionalidad principal implementada en Desktop

- Casos de uso de espacios, categorías/campos dinámicos, artículos, lotes y movimientos; búsqueda FTS5 con código de barras exacto; adjuntos, autenticación/cuentas, hogares y preferencias.
- Préstamos/devoluciones, evaluación periódica de alertas, deduplicación, resolución/reapertura y centro de notificaciones.
- Plano principal único: habitaciones y objetos anidados se ven sin abrir subplanos. Búsqueda resalta el contenedor en 2D/3D.
- Paredes editables y persistentes, puertas y aberturas con historial; geometría 3D de habitaciones, culling según cámara y navegación por teclado/rueda.
- Editor 3D: arrastre X/Z, altura con `Mayús`, inspector en mm (solo dígitos, `Enter`/salida), giro Y, bloqueo e historial compartido. T-10.02: asas de tamaño por eje, sub muebles en dos clics, menú contextual y duplicado sin artículos; puertas/aberturas se ocultan con su pared (zócalo 12 cm). Sin marcadores de artículos 3D.
- F14 en curso: T-14.01 a T-14.06 y T-14.08 a T-14.12 terminadas; sigue T-14.07 (pruebas integrales). Hay seguridad DPAPI, lista blanca con código de 6 dígitos, límites (20/min, 200/día, 10 fotos/día, 10 audios/día), auditoría sin secretos, host tras el login y sección Asistente en `PreferencesWindow`. Alta por foto, texto y nota de voz (transcripción de hasta 1 minuto) con vista previa y datos opcionales; sugerencias de comidas; búsqueda sin mayúsculas ni tildes y parcial; eliminar y mover con confirmación y borrado lógico; campos cerrados solo con botones; mensajes HTML con íconos (`AssistantText`); cantidad en la frase («2 leches»), `/vencimientos`, recetas priorizando lo que vence y resumen diario a las 9:00 (`AssistantDailySummary`); foto recortada por artículo y «✏️ Cambiar nombre» en la vista previa. Telegram y Gemini por HTTP, sin SDK.

## 4. Validación del checkout

El 2026-12-09 se ejecutó desde `home-inventory-desktop`:

```powershell
dotnet test HomeInventory.sln -c Release -m:1
```

Resultado tras T-10.02 (2026-12-10, Debug): 1.597 pruebas (Domain 957, Desktop 640), con T-14.12 integrado, con `-m:1`; las pruebas Desktop corren en serie porque WPF/Helix en paralelo fallaba de forma intermitente. `.gitignore` (`data/`) excluye `src/HomeInventory.Desktop/Data`: un clon limpio no compila. SDK 10.0.402. `dotnet format --verify-no-changes` sigue fallando por CHARSET/ENDOFLINE en archivos antiguos, no en los nuevos.

## 5. Próximo trabajo (según `docs/13-planificacion.md`)

- F9: pendiente T-9.12 (pruebas integrales/estabilización); T-9.06 ya mide el rendimiento 3D con 300+ cajas.
- F10: T-10.01 y T-10.02 terminadas; siguen T-10.03 a T-10.05 (restricciones, arrastre de artículos 3D, historial).
- F14: T-14.01 a T-14.06 y T-14.08 a T-14.12 terminadas; sigue T-14.07 (pruebas integrales). Sin paquetes nuevos.
- F11, F12 y F15 siguen planificadas: seguridad/respaldo, rendimiento/publicación y mejoras futuras. F5, F6 y F13 se retiraron (ADR-024).

## 6. Historial de cambios

| Fecha | Actualización |
|---|---|
| 2026-10-14–12-01 | Dominio, casos de uso, API (retirada después), interfaz, préstamos, avisos, plano 2D/3D, paredes/puertas/aberturas y movimiento 3D. |
| 2026-12-04 | Plano principal único y búsqueda resaltada en 2D/3D. T-9.06: rendimiento 3D con 341 cajas (23 ms geometría, 48 ms carga) y refresco incremental de materiales. Suite Desktop validada: 1.203 pruebas. |
| 2026-12-06 | Planificación F14 (ADR-022/023, T-14.01 a T-14.07). |
| 2026-12-06–07 | T-14.01 a T-14.06: puertos y conversación, gateway de Telegram, cliente de Gemini, consultas, alta por foto y seguridad (DPAPI, lista blanca, límites, auditoría, Ajustes); suite de 1.467. Correcciones: modelo por defecto `gemini-3.5-flash-lite` y URL absolutas en el gateway (el `:` del token se leía como esquema). |
| 2026-12-08 | T-14.08/09: alta por texto, comidas, búsqueda sin tildes, eliminar/mover con confirmación y notas de voz. Suite de 1.551. |
| 2026-12-09 | T-14.10: MIME de audios/fotos por extensión (Telegram manda `application/octet-stream`); mensajes HTML con íconos (`AssistantText`) y campos cerrados solo con botones. |
| 2026-12-09 | ADR-024: se retiran la app móvil, `HomeInventory.Api` (pruebas, JWT, OpenAPI, export en CI), la consulta de códigos de barras y Tailscale; Telegram es el único acceso remoto. Alertas en `AlertEvaluationService` del escritorio (8 pruebas). Suite de 1.474. |
| 2026-12-09 | Migración `RemoveRefreshTokens`: borra solo `refresh_tokens` (sesiones del móvil), con respaldo previo y prueba de que el inventario queda intacto. |
| 2026-12-09 | T-12.06: sistema visual en `Themes/`, carga, login de dos columnas, icono y parpadeo 3D corregido. Ajustes: icono de tareas, iconos de línea, campos, detalle en tarjetas; paleta con iconos sin ayuda fija; tabla inferior con columnas redimensionables y doble clic para ajustar. |
| 2026-12-09 | T-14.11: «2 leches» = 2 unidades sin preguntar cantidad; consulta de vencimientos sin Gemini; recetas con `diasParaVencer` y marca ⏰; resumen diario informativo por chat (vencimientos y stock, `LastSummaryDate`). Suite de 1.540. |
| 2026-12-09 | T-14.12: Gemini da el recuadro (`box_2d`) de cada artículo; al confirmar se guarda cifrado el recorte como foto del artículo nuevo (ADR-023 actualizado). «✏️ Cambiar nombre» en la vista previa de foto, texto y voz. Suite de 1.554. |
| 2026-12-10 | T-10.02: corte 3D de puertas/aberturas con su pared, marcadores 3D retirados, asas por eje, selección en dos clics, campos numéricos, menú contextual y `DuplicateSpaceHandler`. Suite de 1.597. |
