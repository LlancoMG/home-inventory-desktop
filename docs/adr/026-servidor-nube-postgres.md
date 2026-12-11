# ADR-026 · Modo nube: servidor Docker con PostgreSQL, elegible y reversible

Estado: Aceptada
Fecha: 2026-12-11

## Contexto

Con los datos solo en la PC, el asistente de Telegram y los avisos funcionan únicamente con la app abierta (riesgo «El bot no está disponible con la app cerrada», documento 13). La tarea T-15.03 pide un servidor en Docker con PostgreSQL. El usuario pidió además poder **elegir o cambiar entre local y nube, migrando los datos**, y que **en la nube el bot quede corriendo siempre**.

## Decisión

Aprobado por el usuario el 2026-12-11:

- **Conexión:** la app de escritorio usa EF Core directamente contra PostgreSQL. El puerto 5432 queda **público con TLS obligatorio** (`hostssl`, SCRAM-SHA-256; toda conexión sin TLS desde fuera de Docker se rechaza). Si la PC tiene el certificado de la CA propia del servidor, verifica además su identidad (`VerifyFull`); si no, solo cifra (`Require`). No hay API HTTP: se mantiene ADR-024.
- **Paquetes:** `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.0 (licencia PostgreSQL), `Microsoft.Extensions.Hosting` 10.0.0 (MIT) y `SkiaSharp.NativeAssets.Linux.NoDependencies` 2.88.9 (MIT, nativos de SkiaSharp para el contenedor).
- **Arquitectura:**
  - `IInventoryStore` (Infrastructure/Hosting) abstrae el origen de los datos.
  - `AssistantHostService`, `AssistantInventoryAdapter` y `AlertEvaluationService` se movieron de Desktop a `Infrastructure/Hosting` para que los usen la PC y el servidor.
  - `PostgresAppDbContext` hereda el modelo de `AppDbContext` y tiene sus propias migraciones (`Persistence/Postgres/Migrations`).
  - Proyecto nuevo `HomeInventory.Server`: worker de .NET para Linux, sin puertos.
- **Datos fuera del modelo en PostgreSQL:**
  - `items_search`: `tsvector` con `unaccent` y prefijos, equivalente a FTS5.
  - `photo_blobs`: fotos cifradas con AES-GCM, porque la PC y el servidor no comparten carpetas.
  - `app_settings`: ajustes compartidos del asistente.
- **Secretos:**
  - En el servidor, la contraseña de PostgreSQL y la **clave de datos de la nube** (AES-256) llegan como Docker secrets.
  - En la PC se guardan con DPAPI (`data-location.dpapi`).
  - El token del bot, la clave de Gemini y el código de vinculación se guardan cifrados con la clave de datos en `app_settings`. La base nunca ve esa clave, y una marca cifrada (`cloud.key_check`) detecta una clave equivocada.
- **Cambio de ubicación:**
  - Lo hace un administrador desde «Seguridad y respaldo › Ubicación de los datos».
  - `InventoryDataMigrator` copia todas las filas, incluidas las borradas lógicamente, con sus identificadores, versiones y fechas, y sin generar auditoría. También vuelve a cifrar las fotos con la clave de destino y reconstruye el índice de búsqueda.
  - El origen nunca se borra. Al volver a local, la base anterior se aparta con otro nombre. Si la nube ya tiene datos, el usuario elige usarlos o reemplazarlos, con confirmación.
  - Si la copia falla, el destino se vacía.
- **Bot continuo:**
  - En modo nube la PC no hace long polling, porque Telegram admite un solo lector por bot (`AssistantHostState.Remote`).
  - El servidor corre el bot y la evaluación de alertas de todos los hogares, con `restart: unless-stopped` y un healthcheck por latido.
  - Cada 5 segundos sincroniza la lista blanca, la vinculación y las credenciales, y reinicia el bot si cambian.
  - La PC tampoco evalúa alertas ni hace respaldos locales en la nube; un servicio `backup` hace `pg_dump` diario y conserva 7 días.

## Alternativas

- **Tailscale sin puerto público:** más seguro, pero el usuario prefirió TLS público para no instalar nada más.
- **API HTTP:** revertía ADR-024 y exigía un endpoint por caso de uso.
- **Fotos en almacenamiento de objetos (MinIO/S3):** un servicio más que operar para pocos megabytes.
- **Sincronización bidireccional local↔nube:** conflictos difíciles. Se eligió una sola fuente de verdad, migrando de forma explícita.

## Consecuencias

- El bot y los avisos funcionan con la PC apagada.
- En modo nube la app de escritorio necesita red. Si la nube no responde al iniciar, se ofrece reintentar, abrir la copia local solo en esa sesión o salir.
- El servidor queda expuesto en el puerto 5432: hay que mantener PostgreSQL actualizado (`docker compose pull`) y la contraseña fuera del repositorio.
- Perder la clave de datos deja ilegibles las fotos y los ajustes del bot que están en la nube.
- El asistente del servidor atiende un hogar (`server.household_id`, el que migró la PC); los avisos se evalúan para todos.
- Guía de despliegue: `docs/16-servidor-nube.md`.
