# 15 · Registro de decisiones (ADR)

*Proyecto Inventario del Hogar · Documento 15 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Cómo se usa

Un ADR (registro de decisión de arquitectura) explica **qué se decidió, por qué y qué consecuencias tiene**. Este documento resume las decisiones iniciales. Cada decisión nueva se guarda además como archivo propio en `docs/adr/NNN-titulo.md` y se agrega a la lista de abajo. Las decisiones no se borran: si cambian, se crea un ADR nuevo que reemplaza al anterior y el viejo pasa a estado «Reemplazada».

**Plantilla:**

```text
# ADR-NNN · Título
Estado: Propuesta | Aceptada | Reemplazada por ADR-XXX
Fecha:
Contexto: qué problema o necesidad hay.
Decisión: qué se eligió.
Alternativas: qué se descartó y por qué.
Consecuencias: ventajas, costos y riesgos.
```

## 2. Decisiones (iniciales aceptadas el 13/10/2026; posteriores con su fecha)

### ADR-001 · Arquitectura local-first con el servidor en la PC
**Contexto:** datos propios, costo cero, acceso desde el celular. **Decisión:** los datos viven en la PC; el celular se conecta a ella. **Alternativas:** nube desde el inicio (costo y dependencia). **Consecuencias:** si la PC está apagada el celular no conecta (aceptado); la nube queda como evolución.

### ADR-002 · .NET 10 (LTS) y C#
**Contexto:** se pidió la versión LTS vigente. **Decisión:** fijar .NET 10 con `global.json`. **Consecuencias:** soporte largo; verificar compatibilidad de cada paquete.

### ADR-003 · WPF para el escritorio
**Contexto:** uso en Windows y prioridad de estabilidad. **Decisión:** WPF con MVVM. **Alternativas:** Avalonia (multiplataforma, menos recursos 3D), MAUI en escritorio (menos estable). **Consecuencias:** solo Windows; ViewModels reutilizables si se migra.

### ADR-004 · MAUI solo para Android, con plan B
**Contexto:** el celular es Android y se aceptó una alternativa liviana. **Decisión:** MAUI apuntando solo a Android y un spike (T-6.01) para confirmarlo. **Alternativas:** PWA, Avalonia. **Consecuencias:** mismo lenguaje; riesgo de depuración mitigado con dispositivo real.

### ADR-005 · SQLite cifrada con SQLCipher, EF Core y FTS5
**Contexto:** una PC, pocos usuarios, cifrado desde el inicio, búsqueda rápida. **Decisión:** SQLite + SQLCipher + EF Core, búsqueda con FTS5. **Alternativas:** PostgreSQL local (administración innecesaria). **Consecuencias:** simple y rápida; spike T-1.08 valida FTS5; migración posterior a PostgreSQL documentada.

### ADR-006 · Sin MediatR ni AutoMapper; acceso a datos por `IAppDbContext`
**Contexto:** costo cero (ambas bibliotecas pasaron a licencia comercial) y simplicidad. **Decisión:** casos de uso como clases con `HandleAsync`, mapeo manual, EF Core detrás de un puerto sin patrón repositorio. **Consecuencias:** menos magia y dependencias; algo más de código explícito.

### ADR-007 · Clean Architecture simplificada con carpetas por funcionalidad
**Contexto:** debe ser escalable sin sobrecargar un proyecto personal. **Decisión:** capas Domain, Application, Infrastructure, Api y Desktop; dentro de Application, carpetas por funcionalidad. **Consecuencias:** lógica reutilizable por escritorio y API; más proyectos que una solución mínima.

### ADR-008 · API alojada dentro de la app de escritorio
**Contexto:** una sola base y un solo proceso propietario. **Decisión:** Kestrel dentro del proceso WPF; `Api` es una biblioteca; `Server` queda para el futuro. **Consecuencias:** el celular solo conecta con la app abierta (o en la bandeja); no hay conflictos de acceso al archivo de la base.

### ADR-009 · Tailscale para la conectividad
**Contexto:** no abrir puertos y evitar problemas de IP dinámica o CGNAT. **Decisión:** red privada con Tailscale y HTTPS. **Alternativas:** Cloudflare Tunnel, VPS. **Consecuencias:** el celular necesita Tailscale activo; verificar límites del plan gratuito.

### ADR-010 · Identificadores Guid v7, eliminación lógica, `Version` y `HouseholdId`
**Contexto:** sincronización futura y multihogar. **Decisión:** todas las entidades los incluyen desde el día uno. **Consecuencias:** sincronizar y escalar no exige rehacer el modelo.

### ADR-011 · Dos repositorios unidos por un contrato OpenAPI
**Contexto:** se pidió móvil y escritorio por separado. **Decisión:** el móvil no referencia código del escritorio; genera su cliente desde `openapi.json`. **Consecuencias:** independencia total; hay que mantener compatibilidad de la API v1.

### ADR-012 · Notificaciones solo dentro de la app, sin Hangfire
**Contexto:** el usuario quiere avisos internos y costo cero. **Decisión:** `BackgroundService` con `PeriodicTimer` y una bandeja de notificaciones. **Consecuencias:** sin dependencias extra; no hay avisos con la app cerrada.

### ADR-013 · Plano 2D primero, luego 3D con HelixToolkit
**Contexto:** el plano aéreo es lo más útil y simple; el 3D es el mayor riesgo. **Decisión:** construir el plano 2D en F7 y el 3D en F9 y F10, con spike previo. **Consecuencias:** valor temprano y menor riesgo; ambos comparten el mismo modelo y servicio de diseño.

### ADR-014 · Conflictos de edición: preguntar al usuario
**Contexto:** dos dispositivos pueden editar lo mismo. **Decisión:** concurrencia optimista con `Version` y, con sincronización, diálogo que pregunta qué conservar. **Consecuencias:** nunca se pierde un cambio en silencio; más trabajo de interfaz (F13).

### ADR-015 · Idioma y nomenclatura
**Contexto:** documentación en español, identificadores simples. **Decisión:** documentación y comentarios en español; identificadores en inglés; `snake_case` para variables locales y parámetros, `PascalCase` para tipos y miembros; regla de constantes pendiente de confirmar. **Consecuencias:** coherencia verificada con `.editorconfig`; mezcla natural con las APIs de .NET.

### ADR-016 · Pruebas y cobertura
**Contexto:** exigencia del 80 % y costo cero. **Decisión:** xUnit, Shouldly, NSubstitute, Coverlet y FlaUI; la cobertura de interfaz se logra con ViewModels y pruebas de humo. **Consecuencias:** CI estricta; se evitan FluentAssertions 8+ y Moq por licencias o polémica.

### ADR-017 · Ramas cortas, commits convencionales y hooks locales
**Contexto:** repos privados en plan gratuito con posibles límites de protección de ramas. **Decisión:** trunk-based con PR, commits convencionales en español y hooks Husky.Net. **Consecuencias:** historial limpio y `main` protegido por convención y herramienta local.

**Estado del checkout (2026-12-04):** la decisión sigue vigente, pero no se encontró configuración de hooks versionada en el repositorio actual; la protección local registrada históricamente no es reproducible desde este checkout.

### ADR-018 · Spike de MAUI en Android (T-6.01)
**Contexto:** ADR-004 dejó MAUI como decisión provisional y T-6.01 debía confirmarla en un celular real. **Decisión:** mantener MAUI para Android; el workload, el build `net10.0-android` y un APK firmado se probaron en un moto g32, donde la app arranca, renderiza y responde. **Consecuencias:** se requiere Android SDK y JDK 17; para instalar un APK de Debug manualmente hay que usar `-p:EmbedAssembliesIntoApk=true`. Detalle en `docs/adr/018-spike-maui-android.md`.

### ADR-019 · Cliente de la API generado con Kiota (T-6.03)
**Contexto:** ADR-011 exige generar el cliente móvil desde `contract/openapi.json` con una herramienta gratuita. **Decisión:** Kiota (`Microsoft.OpenApi.Kiota` 1.37.0 + `Microsoft.Kiota.Bundle` 2.1.2) con el código generado versionado en `ApiClient/Generated/`, y `Microsoft.Extensions.Http.Resilience` 10.11.0 para reintentos y tiempos máximos. **Alternativas:** NSwag (comunidad, salida monolítica) y cliente escrito a mano (incumple la tarea). **Consecuencias:** `dotnet tool restore` antes de regenerar; el código generado se excluye de la cobertura. Detalle en `docs/adr/019-cliente-api-kiota.md`.

### ADR-020 · Escáner de códigos de barras con ZXing.Net.Maui (T-6.09)
**Contexto:** el documento 08 dejaba pendiente la biblioteca de escaneo para T-6.09; debía ser gratuita y compatible con .NET 10 y Android. **Decisión:** `ZXing.Net.Maui.Controls` 0.10.4 (MIT) con `CameraBarcodeReaderView`, `UseBarcodeReader()` y el servicio `IBarcodeScanner`/`MauiBarcodeScanner`. **Alternativas:** Google ML Kit (bindings más pesados), CommunityToolkit Camera + decodificación manual y bibliotecas comerciales. **Consecuencias:** agrega AndroidX Camera al APK; el permiso `CAMERA` ya existía; la cámara no se prueba por unidad y los ViewModels usan un `IBarcodeScanner` falso. Detalle en `docs/adr/020-escaner-codigos-barras.md`.

### ADR-021 — Consulta de códigos de barras y caché en memoria (T-6.10)
**Contexto:** el móvil debía autocompletar nombre, marca e imagen al escanear, sin llamar directamente a Open Food Facts ni repetir consultas. **Decisión:** endpoint autenticado `GET /lookup/barcode/{code}` en la API; `LookupBarcodeHandler` valida 6–14 dígitos; `OpenFoodFactsBarcodeLookup` consulta el servicio con `HttpClient`; `CachedBarcodeLookup` guarda aciertos 24 h, «no encontrado» 1 h y no cachea fallos, con 500 entradas como máximo. 400/404/503 según el caso. **Alternativas:** consultar desde Android, caché SQLite o no cachear. **Consecuencias:** cambia el contrato y se regenera Kiota; sin paquetes nuevos ni migración; la caché se pierde al reiniciar. Detalle en `docs/adr/021-consulta-codigos-barras.md`.

## 3. Decisiones pendientes

- Constantes en minúsculas o MAYÚSCULAS (ADR-015).
- Mecanismo de instalador: Velopack, MSIX o Inno Setup (F12).
- Si el modo sin conexión (F13) se hace antes de la vista 3D.

## 4. Documentos relacionados

02 Arquitectura · 05 Datos · 06 API · 14 Reglas para agentes
