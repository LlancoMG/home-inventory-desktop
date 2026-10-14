# 06 · API y conectividad

*Proyecto Inventario del Hogar · Documento 06 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

Define cómo el celular se comunica con la PC: servidor HTTP, contrato, autenticación, red privada, manejo de errores y, en una fase posterior, la sincronización sin conexión. Proyecto: `HomeInventory.Api`.

## 2. Diseño del servidor

- **ASP.NET Core Minimal APIs** con Kestrel, organizadas por funcionalidad (`/spaces`, `/items`, `/stock`, `/loans`, `/notifications`, `/auth`).
- `HomeInventory.Api` es una **biblioteca** con los endpoints. En el MVP la **app de escritorio la hospeda** (mismo proceso, una sola base). Se mantiene en segundo plano en la bandeja del sistema aunque se cierre la ventana.
- Para el futuro existe `HomeInventory.Server`: el mismo código como servicio de Windows o contenedor, sin interfaz.
- Los endpoints solo traducen HTTP a casos de uso (documento 04); no contienen reglas de negocio.

## 3. Convenciones

| Tema | Decisión |
|---|---|
| Prefijo y versión | `/api/v1/...`; nunca se rompe v1: solo se agregan campos |
| Formato | JSON, nombres en `camelCase`, fechas ISO 8601 en UTC |
| Contrato | OpenAPI generado por `Microsoft.AspNetCore.OpenApi`, exportado a `contract/openapi.json` en cada compilación de CI |
| Errores | `ProblemDetails` (RFC 9457) con código estable y mensaje en español |
| Paginación | `?page=1&pageSize=50` con `totalCount` |
| Concurrencia | `ETag` con la `Version`; las escrituras envían `If-Match`; versión vieja devuelve `409 Conflict` |
| Salud | `GET /api/v1/health` sin autenticación (para que el móvil sepa si la PC responde) |

## 4. Endpoints principales (v1)

| Grupo | Ejemplos |
|---|---|
| Autenticación | `POST /auth/login`, `POST /auth/refresh`, `POST /auth/logout` |
| Espacios | `GET /spaces/tree`, `GET /spaces/{id}`, `POST /spaces`, `PUT /spaces/{id}`, `POST /spaces/{id}/move` |
| Categorías | `GET /categories`, `POST /categories` |
| Artículos | `GET /items?search=`, `GET /items/{id}`, `POST /items`, `PUT /items/{id}`, `DELETE /items/{id}` |
| Stock | `POST /items/{id}/stock`, `POST /stock-lots/{id}/transfer`, `POST /stock-lots/{id}/adjust`, `GET /items/{id}/movements` |
| Fotos | `POST /attachments` (multipart), `GET /attachments/{id}`, `GET /attachments/{id}/thumbnail` |
| Código de barras | `GET /lookup/barcode/{code}` (el servidor consulta Open Food Facts y guarda en caché) |
| Préstamos | `GET /loans`, `POST /loans`, `POST /loans/{id}/return` |
| Notificaciones | `GET /notifications?since=`, `POST /notifications/{id}/read` |

## 5. Autenticación y sesión

- Inicio de sesión con usuario y contraseña (ASP.NET Core Identity).
- **Token de acceso JWT** de vida corta (15 minutos) y **token de refresco** rotativo, guardado en `SecureStorage` del celular.
- Bloqueo temporal tras varios intentos fallidos y limitación de tasa (`RateLimiter` nativo) en `/auth`.
- Cada petición se asocia a un hogar; el servidor jamás confía en un `householdId` enviado por el cliente.

## 6. Red: cómo llega el celular a la PC

No se abren puertos del router (en muchos proveedores hay CGNAT o IP dinámica). Se usa **Tailscale**:

1. Instalar Tailscale en la PC y en el celular con la misma cuenta.
2. La API escucha en el puerto elegido y el firewall de Windows solo lo permite desde la red de Tailscale.
3. HTTPS con certificado del nombre de la PC en Tailscale (`tailscale cert`, nombre del tipo `mi-pc.tu-red.ts.net`). Android no debe usar HTTP sin cifrar.
4. En la app móvil se configura la dirección del servidor una sola vez.

Notas: verificar las condiciones vigentes del plan personal (límite de usuarios y dispositivos). Si otros familiares usan la app desde sus propios celulares, hace falta invitarlos a la red o compartir el dispositivo de la PC. Dentro de casa también funciona por Tailscale.

## 7. Comportamiento del celular ante fallos

| Situación | Qué muestra la app |
|---|---|
| PC apagada o app cerrada | Mensaje claro «No se pudo conectar con tu PC» y botón Reintentar |
| Sin Tailscale activo | Aviso con indicación de activarlo |
| Token vencido | Renueva solo; si falla, vuelve al inicio de sesión |
| Conflicto (409) | En el MVP: «Este dato cambió, vuelve a cargarlo»; con sincronización: se pregunta al usuario |

Se usan reintentos con espera creciente (`Microsoft.Extensions.Http.Resilience`) y tiempos máximos cortos.

## 8. Tiempo real (opcional)

En el MVP el celular consulta `/notifications?since=` cada cierto tiempo mientras la app está abierta. Más adelante puede reemplazarse por SignalR si hace falta.

## 9. Sincronización sin conexión (fase posterior, F13)

Diseño ya previsto para no rehacer nada:

- Cada entidad tiene `Id` Guid generado en el cliente, `Version` y eliminación lógica.
- El servidor guarda un **registro de cambios** (`ChangeLog`) con un número creciente.
- **Bajada:** `GET /sync/changes?since={n}` entrega los cambios nuevos, incluidas las eliminaciones.
- **Subida:** el móvil guarda en una **cola de salida** (outbox) cada operación hecha sin conexión y la envía al reconectar con la versión base.
- **Conflictos:** si la versión base no coincide, el servidor devuelve 409 con el dato actual y la app **pregunta al usuario**: usar el mío, usar el del servidor o elegir campo por campo.

```mermaid
sequenceDiagram
  participant M as Movil
  participant S as Servidor PC
  M->>S: PUT item con If-Match version 7
  S-->>M: 409 Conflict con la version actual 8
  M->>M: Muestra las diferencias y pregunta al usuario
  M->>S: PUT item con If-Match version 8 y la decision
  S-->>M: 200 OK version 9
```

## 10. Gestión del contrato entre repositorios

- El repo del escritorio publica `contract/openapi.json`.
- El repo móvil guarda una copia en `contract/` y **genera el cliente** con Kiota o NSwag (herramientas gratuitas).
- Cambios incompatibles solo en una nueva versión (`/api/v2`); la v1 se mantiene mientras haya clientes usando.

## 11. Pruebas

Pruebas de integración con `WebApplicationFactory` y SQLite real; pruebas de autorización (un usuario no ve datos de otro hogar); pruebas del contrato (el OpenAPI no cambia sin que se note).

## 12. Documentos relacionados

02 Arquitectura · 04 Aplicación · 08 Móvil · 10 Seguridad
