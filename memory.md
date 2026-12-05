# memory.md — Contexto del proyecto Inventario del Hogar

> Límite: 8.000 caracteres, excluido este encabezado. Mantener solo contexto vigente y verificable; registrar cambios significativos al final.

## 1. Propósito y repositorios

Inventario doméstico local-first para Windows: espacios jerárquicos, artículos y lotes, búsqueda, fotos, préstamos, avisos y plano 2D/3D. La API se aloja en el proceso WPF; SQLite/SQLCipher y las fotos cifradas viven en la PC.

- `home-inventory-desktop`: Domain, Application, Infrastructure, Api, Desktop, pruebas y documentación. Solución `HomeInventory.sln`.
- `home-inventory-mobile`: destino previsto para el cliente MAUI. En el checkout comprobado el 2026-12-04 solo están versionados `.gitignore`, `AGENTS.md` y `README.md`; no hay solución, código, pruebas, workflow ni contrato OpenAPI. Los documentos 06, 08 y 13 conservan resultados móviles históricos que no se pueden reproducir ahora. Recuperar/sincronizar los archivos antes de afirmar que el móvil compila o publicar.
- T-0.10 registra hooks locales, pero no se encontró configuración de hooks versionada; no asumir que bloquean commits a `main`.

## 2. Arquitectura y reglas estables

`Domain` ← `Application` ← `Infrastructure`; `Api` y `Desktop` consumen Application. La API usa Minimal APIs, OpenAPI, JWT, autorización por hogar, `ProblemDetails`, limitación de tasa y concurrencia `ETag`/`If-Match`. El móvil, cuando se restaure, solo consumirá el contrato HTTP; no debe referenciar proyectos Desktop.

- Sin MediatR, AutoMapper ni paquetes comerciales. EF Core detrás de `IAppDbContext`, mapeo manual.
- Datos con `HouseholdId`, borrado lógico y `Version`; hora mediante `IClock` y UTC.
- SQLCipher/EF Core, FTS5, fotos AES-GCM, DPAPI para claves y PBKDF2 para contraseñas.
- Migraciones aditivas. La migración `AddWallPerimeterInitialization` usa `WallPerimeterInitialized` para no regenerar perímetros de habitaciones que el usuario dejó vacíos deliberadamente.
- Documentación y textos en español; identificadores en inglés. Seguir `AGENTS.md` y `docs/14-reglas-agentes.md`.

## 3. Funcionalidad principal implementada en Desktop

- Casos de uso de espacios, categorías/campos dinámicos, artículos, lotes y movimientos; búsqueda FTS5 con código de barras exacto; adjuntos, autenticación/cuentas, hogares y preferencias.
- API con endpoints de espacios, categorías, artículos, stock, fotos, consulta de códigos, préstamos y notificaciones. Open Food Facts usa caché en memoria según ADR-021.
- Préstamos/devoluciones, evaluación periódica de alertas, deduplicación, resolución/reapertura y centro de notificaciones.
- Plano principal único: habitaciones y objetos anidados se ven sin abrir subplanos. Búsqueda resalta el contenedor en 2D/3D.
- Paredes editables y persistentes, puertas y aberturas con historial; geometría 3D de habitaciones, culling según cámara y navegación por teclado/rueda.
- Editor 3D: arrastre de espacios/muebles en X/Z, altura Y con `Mayús`, inspector de medidas en mm, giro Y, bloqueo, persistencia e historial compartido.

## 4. Validación del checkout

El 2026-12-04 se ejecutó desde `home-inventory-desktop`:

```powershell
dotnet test HomeInventory.sln --no-restore
```

Resultado: 1.200 pruebas pasaron, 0 errores (Domain 558, API 73, Desktop 569). SDK observado: 10.0.402. Esta ejecución no recopiló cobertura. El checkout móvil no tiene proyectos ejecutables.

## 5. Próximo trabajo (según `docs/13-planificacion.md`)

- F9: pendientes T-9.06 (medición de rendimiento 3D con 300+ cajas) y T-9.12 (pruebas integrales/estabilización).
- F10: T-10.01 está marcada terminada; siguen T-10.02 a T-10.05 (manipuladores, restricciones/colisiones, arrastre de artículos 3D e historial unificado).
- F11–F15 siguen planificadas: seguridad/respaldo, rendimiento/publicación, sincronización offline y mejoras futuras.
- Bloqueador práctico: recuperar y validar el contenido del repositorio móvil antes de continuar o confirmar el hito M2.

## 6. Historial de cambios

| Fecha | Actualización |
|---|---|
| 2026-10-14–11-23 | Construcción progresiva de dominio, casos de uso, API, interfaz, préstamos, avisos y fases 2D/3D. |
| 2026-11-25–12-01 | Corte 3D según cámara; creación y edición de paredes, puertas y aberturas; persistencia, migraciones y herramientas de plano. |
| 2026-11-30 | T-10.01: movimiento 3D de espacios/muebles y controles del inspector. |
| 2026-12-04 | Plano principal único y búsqueda resaltada en 2D/3D. Suite Desktop validada: 1.200 pruebas. Se acortó esta memoria y se aclaró que el checkout móvil no contiene fuentes ni pruebas. |
