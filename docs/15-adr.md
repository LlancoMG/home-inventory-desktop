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

### ADR-001 · Arquitectura local-first con los datos en la PC
**Contexto:** datos propios y costo cero. **Decisión:** los datos viven en la PC; el acceso remoto se hace con el asistente de Telegram (ADR-024). **Alternativas:** nube desde el inicio (costo y dependencia). **Consecuencias:** si la PC está apagada el bot no responde (aceptado); la nube queda como evolución.

### ADR-002 · .NET 10 (LTS) y C#
**Contexto:** se pidió la versión LTS vigente. **Decisión:** fijar .NET 10 con `global.json`. **Consecuencias:** soporte largo; verificar compatibilidad de cada paquete.

### ADR-003 · WPF para el escritorio
**Contexto:** uso en Windows y prioridad de estabilidad. **Decisión:** WPF con MVVM. **Alternativas:** Avalonia (multiplataforma, menos recursos 3D), MAUI en escritorio (menos estable). **Consecuencias:** solo Windows; ViewModels reutilizables si se migra.

### ADR-005 · SQLite cifrada con SQLCipher, EF Core y FTS5
**Contexto:** una PC, pocos usuarios, cifrado desde el inicio, búsqueda rápida. **Decisión:** SQLite + SQLCipher + EF Core, búsqueda con FTS5. **Alternativas:** PostgreSQL local (administración innecesaria). **Consecuencias:** simple y rápida; spike T-1.08 valida FTS5; migración posterior a PostgreSQL documentada.

### ADR-006 · Sin MediatR ni AutoMapper; acceso a datos por `IAppDbContext`
**Contexto:** costo cero (ambas bibliotecas pasaron a licencia comercial) y simplicidad. **Decisión:** casos de uso como clases con `HandleAsync`, mapeo manual, EF Core detrás de un puerto sin patrón repositorio. **Consecuencias:** menos magia y dependencias; algo más de código explícito.

### ADR-007 · Clean Architecture simplificada con carpetas por funcionalidad
**Contexto:** debe ser escalable sin sobrecargar un proyecto personal. **Decisión:** capas Domain, Application, Infrastructure y Desktop; dentro de Application, carpetas por funcionalidad. **Consecuencias:** lógica reutilizable por el escritorio y el asistente; más proyectos que una solución mínima. (La capa Api se retiró con ADR-024).

### ADR-008 · Un solo proceso propietario de la base
**Contexto:** una sola base y un solo proceso propietario. **Decisión:** la app WPF es el único proceso que abre la base; el asistente de Telegram y la evaluación de alertas corren dentro de ella. Hasta ADR-024 también hospedaba la API con Kestrel. **Consecuencias:** el bot solo responde con la app abierta (o en la bandeja); no hay conflictos de acceso al archivo de la base.

### ADR-010 · Identificadores Guid v7, eliminación lógica, `Version` y `HouseholdId`
**Contexto:** sincronización futura y multihogar. **Decisión:** todas las entidades los incluyen desde el día uno. **Consecuencias:** sincronizar y escalar no exige rehacer el modelo.

### ADR-012 · Notificaciones solo dentro de la app, sin Hangfire
**Contexto:** el usuario quiere avisos internos y costo cero. **Decisión:** evaluación periódica con `PeriodicTimer` (desde ADR-024, `AlertEvaluationService` en el escritorio) y una bandeja de notificaciones. **Consecuencias:** sin dependencias extra; no hay avisos con la app cerrada.

### ADR-013 · Plano 2D primero, luego 3D con HelixToolkit
**Contexto:** el plano aéreo es lo más útil y simple; el 3D es el mayor riesgo. **Decisión:** construir el plano 2D en F7 y el 3D en F9 y F10, con spike previo. **Consecuencias:** valor temprano y menor riesgo; ambos comparten el mismo modelo y servicio de diseño.

### ADR-014 · Conflictos de edición: preguntar al usuario
**Contexto:** la ventana de escritorio y el asistente pueden editar lo mismo. **Decisión:** concurrencia optimista con `Version`; ante un conflicto se pide volver a cargar. **Consecuencias:** nunca se pierde un cambio en silencio.

### ADR-015 · Idioma y nomenclatura
**Contexto:** documentación en español, identificadores simples. **Decisión:** documentación y comentarios en español; identificadores en inglés; `snake_case` para variables locales y parámetros, `PascalCase` para tipos y miembros; regla de constantes pendiente de confirmar. **Consecuencias:** coherencia verificada con `.editorconfig`; mezcla natural con las APIs de .NET.

### ADR-016 · Pruebas y cobertura
**Contexto:** exigencia del 80 % y costo cero. **Decisión:** xUnit, Shouldly, NSubstitute, Coverlet y FlaUI; la cobertura de interfaz se logra con ViewModels y pruebas de humo. **Consecuencias:** CI estricta; se evitan FluentAssertions 8+ y Moq por licencias o polémica.

### ADR-017 · Ramas cortas, commits convencionales y hooks locales
**Contexto:** repos privados en plan gratuito con posibles límites de protección de ramas. **Decisión:** trunk-based con PR, commits convencionales en español y hooks Husky.Net. **Consecuencias:** historial limpio y `main` protegido por convención y herramienta local.

**Estado del checkout (2026-12-04):** la decisión sigue vigente, pero no se encontró configuración de hooks versionada en el repositorio actual; la protección local registrada históricamente no es reproducible desde este checkout.

### ADR-022 · Asistente por Telegram alojado en la app de escritorio (F14)
**Contexto:** varios miembros del hogar querían consultar ubicación y stock y cargar artículos desde el celular, sin abrir puertos ni contratar servicios. **Decisión:** un bot de Telegram opcional dentro del proceso WPF, con long polling, lista blanca por chat/usuario, confirmación obligatoria antes de escribir y destino elegido en el chat. La app debe estar abierta o en la bandeja. **Alternativas:** WhatsApp (cuenta Business, número y webhook público), PWA propia (más desarrollo) y correo (peor experiencia). **Consecuencias:** no hay endpoints ni certificados nuevos; el bot depende de Telegram y de que la app esté activa; el token es un secreto y los chats de bots no son de extremo a extremo. Detalle en `docs/adr/022-asistente-telegram.md`.

### ADR-023 · Gemini para intención y visión, con fotos descartadas (F14)
**Contexto:** hacía falta interpretar lenguaje natural y reconocer objetos en fotos sin sumar costo ni complejidad. **Decisión:** usar la API de Gemini por HTTPS con un modelo configurable y salida JSON estructurada; la app valida todo, la búsqueda FTS se intenta primero y el modelo nunca escribe ni elige identificadores. Las fotos se reencodifican sin metadatos, se envían solo para el análisis y se descartan. **Alternativas:** modelo local con Ollama (más privado pero pesado y de menor calidad), OpenAI (costo) y reglas sin IA (menos flexible). **Consecuencias:** texto y fotos salen hacia Google; la cuota gratuita y las condiciones pueden cambiar; el puerto permite un proveedor local futuro. Detalle en `docs/adr/023-gemini-vision-privacidad.md`.

### ADR-024 · Retiro del cliente móvil y de la API HTTP; Telegram como acceso remoto
**Contexto:** el bot de Telegram ya cubre consultas y altas desde el celular; mantener además una app MAUI y una API duplicaba el esfuerzo. **Decisión:** se retiran el repositorio móvil, `HomeInventory.Api`, el contrato OpenAPI, JWT, Tailscale y la consulta de códigos de barras; la evaluación de alertas pasa a `AlertEvaluationService` en el escritorio. Reemplaza a ADR-004, 009, 011 y 018 a 021, que se eliminaron del registro. **Alternativas:** conservar la API sin cliente (puerto abierto y código sin uso) o mantener ambos clientes. **Consecuencias:** la PC no escucha conexiones entrantes; la tabla `refresh_tokens` se eliminó después con la migración `RemoveRefreshTokens`, con aprobación del usuario. Detalle en `docs/adr/024-retiro-movil-y-api.md`.

### ADR-025 · Instalador con Velopack, sin búsqueda de actualizaciones (F12)
**Contexto:** el hito M5 pide un instalador. El repositorio es privado, así que leer las Releases de GitHub exigiría guardar un token. **Decisión:** Velopack 1.2.161 (MIT), solo instalador, empaquetado con `tools/publish-release.ps1` (`win-x64` autocontenido, `vpk` como herramienta local). El id `HomeInventory` instala en `%LOCALAPPDATA%\HomeInventory`, separado de los datos. **Alternativas:** actualización automática desde carpeta o URL (queda para después), GitHub Releases (token), MSIX (certificado) e Inno Setup. **Consecuencias:** instalador de unos 97 MB sin firmar (SmartScreen puede advertir); cada versión nueva se instala con su `Setup.exe`. Detalle en `docs/adr/025-instalador-velopack.md`.

### ADR-026 · Modo nube: servidor Docker con PostgreSQL, elegible y reversible (F15)
**Contexto:** el bot y los avisos solo funcionaban con la PC encendida; el usuario quiere elegir entre local y nube, migrar los datos en ambos sentidos y que en la nube el bot corra siempre. **Decisión:** EF Core directo contra PostgreSQL con TLS público obligatorio (sin API, se mantiene ADR-024); `PostgresAppDbContext` con migraciones propias; `HomeInventory.Server` (worker Linux en Docker) corre el bot, los avisos y la sincronización de Ajustes; fotos y secretos del bot cifrados con una clave de datos que llega como Docker secret y en la PC se guarda con DPAPI; `InventoryDataMigrator` copia todo sin borrar el origen. Paquetes aprobados: Npgsql EF Core, Microsoft.Extensions.Hosting y los nativos Linux de SkiaSharp. **Alternativas:** Tailscale sin puerto público, API HTTP, MinIO para fotos, sincronización bidireccional. **Consecuencias:** bot 24 h; en modo nube la PC necesita red; el puerto 5432 queda expuesto con TLS y SCRAM; perder la clave de datos deja ilegibles fotos y ajustes del bot. Detalle en `docs/adr/026-servidor-nube-postgres.md` y guía en `docs/16-servidor-nube.md`.

## 3. Decisiones pendientes

- Constantes en minúsculas o MAYÚSCULAS (ADR-015).
- Mecanismo de instalador (F12): resuelta el 2026-12-10 con ADR-025 (Velopack, solo instalador).
- Si se habilita un proveedor local (por ejemplo, Ollama) como alternativa a Gemini (F14).

## 4. Documentos relacionados

02 Arquitectura · 05 Datos · 06 Conectividad · 14 Reglas para agentes
