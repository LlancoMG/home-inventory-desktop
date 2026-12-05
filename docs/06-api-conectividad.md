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
| Enums | Texto en `camelCase` (`home`, `room`, `kilogram`) para que el móvil no dependa del orden numérico |
| Contrato | OpenAPI generado por `Microsoft.AspNetCore.OpenApi`, exportado a `contract/openapi.json` en cada compilación de CI |
| Errores | `ProblemDetails` (RFC 9457) con código estable y mensaje en español |
| Paginación | `?page=1&pageSize=50` con `totalCount` |
| Concurrencia | `ETag` con la `Version`; las escrituras de espacios y artículos envían `If-Match`; versión vieja devuelve `409 Conflict` |
| Salud | `GET /api/v1/health` sin autenticación (para que el móvil sepa si la PC responde) |

## 4. Endpoints principales (v1)

| Grupo | Ejemplos |
|---|---|
| Autenticación | `POST /auth/login`, `POST /auth/refresh`, `POST /auth/logout` |
| Espacios | `GET /spaces/tree`, `GET /spaces/layout`, `GET /spaces/{id}`, `POST /spaces`, `PUT /spaces/{id}`, `POST /spaces/{id}/move`, `DELETE /spaces/{id}` |
| Categorías | `GET /categories`, `POST /categories` |
| Artículos | `GET /items?search=`, `GET /items/{id}`, `POST /items`, `PUT /items/{id}`, `DELETE /items/{id}`, `POST /items/{id}/move` |
| Stock | `POST /items/{id}/stock`, `POST /stock-lots/{id}/transfer`, `POST /stock-lots/{id}/adjust`, `POST /stock-lots/{id}/remove`, `GET /items/{id}/movements` |
| Fotos | `POST /attachments` (multipart: `file`, `ownerType`, `ownerId`, `isPrimary`), `GET /attachments/{id}`, `GET /attachments/{id}/thumbnail` |
| Código de barras | `GET /lookup/barcode/{code}` (el servidor consulta Open Food Facts y guarda el resultado en caché en memoria 24 h) |
| Préstamos | `GET /loans`, `POST /loans`, `POST /loans/{id}/return` |
| Notificaciones | `GET /notifications?onlyUnread=&since=`, `POST /notifications/{id}/read` |

Estado actual: autenticación (`T-5.02`), espacios, categorías, artículos, búsqueda, stock, préstamos y notificaciones (`T-5.03`), fotos (`T-5.04`), concurrencia optimista (`T-5.06`) y códigos de barras (`T-6.10`, ADR-021).

`GET /api/v1/spaces/layout` incluye la geometría de paredes y puertas/aberturas en la propiedad `walls` de cada espacio. El editor WPF guarda ese conjunto mediante casos de uso locales; actualmente no hay endpoints HTTP para crear o modificar paredes, puertas o aberturas.

`GET /api/v1/lookup/barcode/{code}` exige autenticación; devuelve `400` con `Barcode.InvalidFormat` si el código no tiene entre 6 y 14 dígitos, `404` con `Barcode.NotFound` si Open Food Facts no conoce el producto y `503` con `Barcode.Unavailable` si el servicio externo falla o tarda más de 10 s. Los aciertos se cachean 24 h y los códigos desconocidos 1 h (máximo 500 entradas).

## 5. Autenticación y sesión

- Inicio de sesión con usuario y contraseña usando las cuentas PBKDF2 existentes; no se duplica la validación en la API.
- **Token de acceso JWT** de 15 minutos, firmado con HMAC-SHA256, con `sub`, `household_id`, `unique_name` y `display_name`.
- **Token de refresco** de 32 bytes aleatorios, 30 días de vida y guardado únicamente como hash SHA-256 en `refresh_tokens`. Se rota en cada uso: el anterior queda revocado y una reutilización devuelve 401.
- `POST /api/v1/auth/logout` revoca el token de refresco de forma idempotente.
- Bloqueo temporal tras varios intentos fallidos y limitación de tasa nativa (`RateLimiter`) de 10 solicitudes por minuto y por IP en `/auth`; al superarla se devuelve 429 como `ProblemDetails`.
- La clave de firma (`Jwt:SigningKey`) la aporta el host. En el escritorio `JwtSigningKeyProvider` genera una clave de 64 bytes una sola vez y la guarda cifrada con DPAPI en `jwt-signing.key.dpapi`; nunca se guarda en texto plano ni en el repositorio.
- Cada petición se asocia a un hogar; el servidor jamás confía en un `householdId` enviado por el cliente. El `household_id` del JWT se compara con el hogar del contexto de datos y, si no coincide, se devuelve 403.

## 6. Red: cómo llega el celular a la PC

### 6.1 Diseño

No se abren puertos del router (en muchos proveedores hay CGNAT o IP dinámica). Se usa **Tailscale** como red privada y **Tailscale Serve** como terminador HTTPS:

```text
Celular Android (100.x.y.z)
   │  HTTPS 443 por WireGuard
   ▼
Tailscale Serve  ── certificado Let's Encrypt del tailnet, renovado solo
   │  HTTP 127.0.0.1:5080 (loopback)
   ▼
HomeInventory.Desktop → Kestrel
```

Kestrel habla **HTTP** y escucha en `0.0.0.0:5080`; el cifrado lo aporta Tailscale Serve. Así la app no maneja certificados ni renovaciones, y el celular nunca usa HTTP sin cifrar. `tailscale funnel` **no se usa**: publicaría el servidor en Internet.

### 6.2 Requisitos

- Cuenta de Tailscale con la PC y el celular en el **mismo tailnet**.
- **MagicDNS** y **HTTPS Certificates** habilitados en la consola de administración (DNS).
- La app de escritorio abierta y con sesión iniciada: Kestrel arranca después del login.
- PowerShell como administrador para las reglas de firewall.
- Verificar los límites vigentes del plan personal (usuarios y dispositivos).

### 6.3 Instalar y conectar Tailscale

1. Instalar Tailscale en la PC y en el celular; iniciar sesión con la misma cuenta.
2. En la PC, comprobar que ambos equipos aparecen conectados:

   ```powershell
   tailscale status
   ```

3. Anotar el nombre DNS de la PC, del tipo `mi-pc.tu-red.ts.net`. Es la dirección que usará el celular.
4. En la consola de Tailscale, abrir **Machines**, elegir la PC y usar **Disable key expiry** para que el servidor no deje de responder cada vez que vence la clave. Es un equilibrio entre comodidad y seguridad; si se prefiere, reautenticar cuando corresponda.

### 6.4 Publicar HTTPS con Tailscale Serve

En la PC, con Tailscale activo:

```powershell
tailscale serve --bg --https=443 http://127.0.0.1:5080
tailscale serve status
```

- `--bg` deja la regla activa aunque se cierre la terminal.
- La primera vez puede tardar unos segundos en emitir el certificado; requiere HTTPS habilitado en el tailnet.
- La URL pública dentro del tailnet es `https://mi-pc.tu-red.ts.net` (sin puerto: Serve usa 443).
- Para quitarla: `tailscale serve reset`.
- Si se cambió el puerto de la API con `HOMEINVENTORY_API_PORT`, hay que apuntar Serve al puerto nuevo.

`tailscale cert` sirve para obtener los archivos del certificado, pero el host de escritorio no los lee: la vía soportada es **Tailscale Serve**. No hace falta instalar el certificado en Windows ni en Android; lo emite una CA pública y el celular ya la confía.

### 6.5 Firewall de Windows

**Modo recomendado (Tailscale Serve).** El puerto 5080 solo debe ser accesible por loopback; el tráfico del tailnet entra por 443 y lo atiende Tailscale.

```powershell
# Ver reglas existentes de la app
Get-NetFirewallRule -DisplayName "*HomeInventory*"

# Quitar una regla amplia creada por error
Remove-NetFirewallRule -DisplayName "HomeInventory API" -ErrorAction SilentlyContinue

# Bloquear 5080 entrante en todas las redes (loopback no se filtra)
New-NetFirewallRule -DisplayName "HomeInventory API (bloquear 5080)" `
  -Direction Inbound -Action Block -Protocol TCP -LocalPort 5080 -Profile Any
```

Cuando Windows pregunte por el acceso de red la primera vez, **no** habilitar redes privadas ni públicas. La regla de bloqueo es defensa en profundidad: aunque Kestrel escuche en `0.0.0.0`, nadie fuera de la PC puede alcanzar el puerto.

**Modo directo (sin Serve, solo diagnóstico).** El celular se conecta a `http://100.x.y.z:5080`; no se recomienda para uso real porque el tráfico no va cifrado de extremo a extremo. La regla debe limitarse al rango de Tailscale:

```powershell
New-NetFirewallRule -DisplayName "HomeInventory API (Tailscale)" `
  -Direction Inbound -Action Allow -Protocol TCP -LocalPort 5080 `
  -RemoteAddress 100.64.0.0/10 -Profile Any
```

Android bloquea tráfico sin cifrar por defecto; el modo directo exige habilitar *cleartext* y no debe quedar en una versión publicada.

### 6.6 Configurar la app móvil

1. En la pantalla **Conexión**, escribir `https://mi-pc.tu-red.ts.net`.
2. Usar **Probar conexión**: consulta `GET /api/v1/health` (anónimo) y debe responder `{ "status": "ok" }`.
3. Iniciar sesión con la cuenta creada en el escritorio.
4. Mantener Tailscale activo en el celular; si está apagado, la app muestra el aviso correspondiente.
5. No hace falta agregar una CA propia ni aceptar certificados inválidos: el certificado de Tailscale es válido y se renueva solo.

### 6.7 Verificación (prueba)

| Paso | Comando o acción | Resultado esperado |
|---|---|---|
| 1 | `tailscale status` en la PC | PC y celular `active` |
| 2 | `tailscale serve status` | `https://mi-pc.tu-red.ts.net` → `http://127.0.0.1:5080` |
| 3 | `Invoke-RestMethod https://mi-pc.tu-red.ts.net/api/v1/health` | `status = ok` |
| 4 | `Invoke-WebRequest https://mi-pc.tu-red.ts.net/api/v1/spaces/tree` sin token | `401` con `ProblemDetails` |
| 5 | Celular con datos móviles y Tailscale activo | health y login correctos |
| 6 | Celular con Tailscale apagado | error de conexión claro y botón Reintentar |
| 7 | Otro equipo fuera del tailnet | no resuelve ni conecta |
| 8 | Desde la LAN: `Test-NetConnection <IP-LAN> -Port 5080` | `TcpTestSucceeded : False` |
| 9 | `curl.exe -v https://mi-pc.tu-red.ts.net/api/v1/health` | `SSL certificate verify ok` |

Comprobación rápida desde la PC:

```powershell
$base = "https://mi-pc.tu-red.ts.net"
Invoke-RestMethod "$base/api/v1/health"
try { Invoke-WebRequest "$base/api/v1/spaces/tree" } catch { $_.Exception.Response.StatusCode.value__ }
```

### 6.8 Problemas frecuentes

| Síntoma | Causa probable | Solución |
|---|---|---|
| `tailscale serve` indica que HTTPS no está habilitado | Faltan MagicDNS o certificados | Habilitarlos en la consola y reintentar |
| `502 Bad Gateway` al abrir la URL | Kestrel no está corriendo | Iniciar sesión en el escritorio y revisar la barra de estado |
| `ERR_NAME_NOT_RESOLVED` en el celular | Tailscale apagado o MagicDNS deshabilitado | Activar Tailscale y verificar MagicDNS |
| Error de certificado | Reloj del dispositivo desfasado o nombre incorrecto | Corregir la hora y usar el nombre exacto del tailnet |
| Funciona en Wi-Fi pero no con datos móviles | Ahorro de energía corta la VPN | Excluir Tailscale del ahorro de energía |
| `5080` ocupado | Otro proceso usa el puerto | Definir `HOMEINVENTORY_API_PORT` y actualizar Serve |
| `401` después de mucho tiempo | Token de acceso vencido y refresco inválido | Volver a iniciar sesión |

### 6.9 Límites y seguridad

- Sin puertos abiertos en el router y sin exposición pública: solo dispositivos del tailnet alcanzan la PC.
- Las ACL del tailnet permiten restringir qué usuarios o dispositivos llegan al puerto 443 de la PC.
- La configuración de Serve es por máquina y persiste tras reiniciar; `tailscale serve reset` la elimina.
- Si cambia el nombre de la PC en Tailscale, hay que actualizar la dirección en el celular.
- Tailscale ve metadatos de conexión (quién se conecta a quién), no el contenido: la API viaja dentro del túnel TLS.
- El plan personal tiene límites de usuarios y dispositivos; para varios familiares hay que invitarlos al tailnet o compartir la PC.
- Dentro de casa también se puede usar Tailscale; no es necesario mantener dos configuraciones distintas.

## 7. Comportamiento del celular ante fallos

| Situación | Qué muestra la app |
|---|---|
| PC apagada o app cerrada | Mensaje claro «No se pudo conectar con tu PC» y botón Reintentar |
| Sin Tailscale activo | Aviso con indicación de activarlo |
| Token vencido | Renueva solo; si falla, vuelve al inicio de sesión |
| Conflicto (409) | En el MVP: «Este dato cambió, vuelve a cargarlo»; con sincronización: se pregunta al usuario |

Se usan reintentos con espera creciente (`Microsoft.Extensions.Http.Resilience`) y tiempos máximos cortos.

## 8. Tiempo real (opcional)

En el MVP el celular consulta `/notifications?since=` cada cierto tiempo mientras la app está abierta (implementado en `T-5.03`). Más adelante puede reemplazarse por SignalR si hace falta.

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
- El repo móvil guarda una copia en `contract/` y **genera el cliente con Kiota** (`Microsoft.OpenApi.Kiota` 1.37.0, herramienta local del repositorio) sobre `Microsoft.Kiota.Bundle` 2.1.2 (MIT). El código generado se versiona en `src/HomeInventory.Mobile/ApiClient/Generated/` y se regenera con `dotnet tool restore` y `dotnet kiota generate` (ADR-019).
- Cambios incompatibles solo en una nueva versión (`/api/v2`); la v1 se mantiene mientras haya clientes usando.

## 11. Pruebas

Las pruebas de la API usan `WebApplicationFactory` y `TestServer` desde `T-5.08`: no abren puertos y reemplazan la base, el reloj, las fotos y el indexador por dobles en memoria. Se prueban el login, la rotación y revocación del refresco, la validación del JWT, el rate limiting y los errores `ProblemDetails`. Desde `T-5.03` también se prueban el CRUD de espacios, categorías y artículos, la búsqueda FTS5, los movimientos de stock, la validación, el aislamiento entre hogares (403) y la presencia de las rutas en OpenAPI. Desde `T-5.04` se prueba la subida multipart, la descarga, la miniatura, el propietario inexistente, el formato inválido y la ausencia de rutas internas en la respuesta.

Desde `T-5.05` las pruebas del escritorio levantan el host real en loopback con puerto `0`: comprueban salud anónima, 401 sin token, login con una cuenta creada desde el escritorio, `spaces/tree` autenticado y que iniciar dos veces no crea un segundo host. También verifican que la clave JWT es estable, distinta por carpeta y que el archivo guardado no contiene la clave en claro.

Desde `T-5.06` se prueba que `GET /spaces/{id}` y `GET /items/{id}` devuelven `ETag`, que una escritura con `If-Match` correcto actualiza y devuelve el ETag nuevo, que un ETag viejo produce `409` con `Concurrency.VersionMismatch`, que `If-Match: *` y un ETag débil o sin comillas se aceptan y que una cabecera inválida devuelve `400` con `Api.InvalidIfMatch`.

`T-5.07` no agrega pruebas automatizadas porque es una guía de infraestructura: la verificación es manual y está detallada en la sección 6.7 (salud, 401 sin token, acceso desde datos móviles, rechazo fuera del tailnet, puerto bloqueado en la LAN y certificado válido).

## 12. Estado de implementación

En `T-5.01` se preparó `HomeInventory.Api` como biblioteca:

- `AddHomeInventoryApi` registra OpenAPI (`Microsoft.AspNetCore.OpenApi` 10.0.13, licencia MIT) y `ProblemDetails`.
- `UseHomeInventoryApi` agrega el manejo de excepciones y respuestas de estado, publica `/openapi/v1.json` y monta el grupo `/api/v1`.
- `GET /api/v1/health` es anónimo y devuelve `{ "status": "ok" }`.
- `ApiProblemDetails` traduce los `Error` de Application a `ProblemDetails` con un campo `code` estable; los errores HTTP sin cuerpo también usan ProblemDetails.
- El host Kestrel y la bandeja del sistema se conectaron en `T-5.05`; los endpoints de negocio se agregaron en `T-5.03`.

En `T-5.02` se agregó la autenticación:

- `AddHomeInventoryAuthentication` registra JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.13, licencia MIT), `LoginHandler`, `AuthSessionService`, autorización y el limitador de tasa.
- `POST /api/v1/auth/login` valida con `LoginHandler` y entrega `accessToken`, `refreshToken`, vencimientos y datos del usuario.
- `POST /api/v1/auth/refresh` rota el refresco y `POST /api/v1/auth/logout` lo revoca. El valor original del refresco nunca se guarda: solo su hash SHA-256.
- La tabla `refresh_tokens` y la migración `AddRefreshTokens` son incrementales. Los endpoints de autenticación solo se montan cuando el host registra `AddHomeInventoryAuthentication`.

En `T-5.03` se agregaron los endpoints de negocio:

- `AddHomeInventoryApi` registra los casos de uso de espacios, categorías, artículos, búsqueda y stock, y serializa los enums como texto `camelCase`.
- Los endpoints solo se montan cuando el host registra `AddHomeInventoryAuthentication`; todos exigen JWT salvo salud y autenticación.
- Rutas: `/api/v1/spaces/tree`, `/layout` y `/{id}`; `/api/v1/categories`; `/api/v1/items` (búsqueda y CRUD), `/{id}/move`, `/{id}/stock` y `/{id}/movements`; `/api/v1/stock-lots/{id}/transfer`, `/adjust` y `/remove`.
- `HttpCurrentUser` toma `sub` y `household_id` de los claims. `HouseholdAccessFilter` devuelve 403 si el hogar del token no coincide con `IAppDbContext.HouseholdId`.
- `IItemSearchIndexer` actualiza FTS5 al crear o editar un artículo. El host de `T-5.05` registra `IAppDbContext`, `ISearchService` e `IItemSearchIndexer`, y deja que `AddHomeInventoryAuthentication` registre `ICurrentUser` como `HttpCurrentUser` (no reutiliza la sesión de escritorio para la API).

En `T-5.03` (cierre 2026-11-15) se completaron préstamos y notificaciones:

- `GET /api/v1/loans?status=open|returned|overdue` lista los préstamos con el nombre del artículo y del contacto; `POST /api/v1/loans` crea el préstamo y responde `201` con `CreatedResponse`; `POST /api/v1/loans/{id}/return` repone la cantidad en el espacio indicado y responde `204`. Errores estables: `Api.InvalidLoanStatus`, `Loan.InvalidQuantity`, `Loan.InvalidExpectedReturnDate`, `Loan.AlreadyReturned`, `Loan.LotNotFound`, `Loan.ContactNotFound`, `Loan.NotFound` y `Loan.SpaceNotFound`.
- `GET /api/v1/notifications?onlyUnread=&since=` filtra por no leídas y por fecha de creación (`CreatedAtUtc > since`); `POST /api/v1/notifications/{id}/read` marca como leída una notificación de la cuenta o del hogar. Errores: `Notification.NotFound` y `Notification.NotActive` (`409`).

En `T-5.04` se agregaron los endpoints de fotos:

- `POST /api/v1/attachments` recibe `multipart/form-data` con `file`, `ownerType` (`item` o `space`), `ownerId` e `isPrimary` opcional. Devuelve `201` con el identificador y los metadatos; no expone rutas internas del disco.
- `GET /api/v1/attachments/{id}` descarga la imagen completa y `GET /api/v1/attachments/{id}/thumbnail` la miniatura. Ambos exigen JWT y devuelven `image/jpeg`.
- El almacenamiento sigue siendo `EncryptedPhotoStorageService` (AES-256-GCM); la API solo traduce HTTP y no reimplementa el procesamiento de imágenes. El host de `T-5.05` registra `IPhotoStorageService`.
- Errores estables: `Api.MissingFile`, `Api.InvalidOwnerType`, `Api.InvalidOwnerId`, `Api.InvalidBody`, `Attachment.OwnerNotFound`, `Attachment.InvalidContentType` y `Attachment.NotFound`.

En `T-5.05` se conectó el host con el escritorio:

- `ApiHostService` construye una `WebApplication` con Kestrel dentro del proceso de WPF y registra `IAppDbContext`, `ISearchService`, `IItemSearchIndexer`, `IPhotoStorageService`, `IClock`, `IPasswordHasher` y `AddHomeInventoryAuthentication`. `ICurrentUser` queda como `HttpCurrentUser`; la sesión de escritorio no se reutiliza para la API.
- Usa la misma base cifrada y el mismo almacenamiento de fotos que la interfaz, sin abrir una segunda base.
- Escucha en `0.0.0.0:5080` por defecto. El puerto se puede cambiar con la variable de entorno `HOMEINVENTORY_API_PORT`; `ApiHostOptions.FromEnvironment` valida el rango 1–65535 y cae en 5080 si el valor no es válido.
- El host se inicia después del inicio de sesión y se detiene al salir. Si no puede arrancar, la app sigue funcionando y avisa que el celular no podrá conectarse.
- `StartAsync` es idempotente y `StopAsync`/`DisposeAsync` liberan Kestrel. La dirección y el puerto reales se leen de `IServerAddressesFeature`, lo que permite usar el puerto `0` en pruebas.
- El icono de bandeja permite volver a abrir la ventana o salir; cerrar la ventana la oculta y mantiene la API activa.

En `T-5.06` se agregó concurrencia optimista con `ETag` e `If-Match`:

- `GET /api/v1/spaces/{id}` y `GET /api/v1/items/{id}` devuelven un `ETag` fuerte con la `Version` del recurso (`"3"`). El `Version` también viaja dentro de `SpaceDto` e `ItemDto`.
- `PUT /spaces/{id}`, `POST /spaces/{id}/move`, `DELETE /spaces/{id}`, `PUT /items/{id}` y `DELETE /items/{id}` aceptan `If-Match`. Si la versión enviada no coincide con la actual, el caso de uso devuelve `Concurrency.VersionMismatch` y la API responde `409 Conflict` como `ProblemDetails`.
- Una escritura correcta devuelve el nuevo `ETag`; el cliente debe usarlo en la siguiente escritura. Si `If-Match` no se envía, la escritura sigue funcionando sin comprobación para no romper clientes antiguos. `If-Match: *` equivale a «cualquier versión actual».
- Se aceptan ETag entre comillas, sin comillas y débiles (`W/"3"`). Una cabecera con formato inválido devuelve `400` con `Api.InvalidIfMatch`.
- Las operaciones sobre lotes de stock (`/stock-lots/{id}/...` y `/items/{id}/move`) todavía no exponen ETag porque el lote no tiene un `GET` propio; quedan para una tarea posterior de stock.

En `T-5.07` se documentó la red y se definió su verificación:

- La sección 6 reúne la guía completa: requisitos, instalación de Tailscale, MagicDNS/HTTPS, publicación con `tailscale serve`, firewall para el modo Serve y el modo directo, configuración del móvil, tabla de verificación y problemas frecuentes.
- Kestrel sigue hablando HTTP en `0.0.0.0:5080`; el cifrado lo termina Tailscale Serve en el puerto 443. Se corrigió la idea anterior de usar `tailscale cert` dentro del host: la app no lee archivos de certificado.
- El firewall recomendado bloquea el 5080 entrante y deja que solo Tailscale Serve llegue por loopback. El modo directo queda limitado a `100.64.0.0/10` y solo para diagnóstico.
- La verificación manual cubre salud, 401 sin token, acceso desde datos móviles, rechazo fuera del tailnet, bloqueo del puerto en la LAN y validez del certificado.

En `T-5.08` se migraron las pruebas de integración a `WebApplicationFactory`:

- `HomeInventory.Api.TestHost` es un host mínimo con `Program`, la API y la autenticación; existe solo para pruebas y no se publica.
- `ApiWebApplicationFactory` reemplaza `IAppDbContext`, `ISearchService`, `IItemSearchIndexer`, `IClock`, `IPasswordHasher` y `IPhotoStorageService` por SQLite en memoria, reloj falso y fotos temporales.
- `AuthTestHost` conserva su superficie (`Client`, IDs de hogar/usuario/categoría/espacio y `CreateAccessToken`) y ahora usa `TestServer`, sin abrir puertos ni depender de direcciones loopback.
- `ApiEndpointsTests` también usa `TestServer` para el caso sin autenticación.
- Se agregó `Microsoft.AspNetCore.Mvc.Testing` 10.0.13 (MIT) al proyecto de pruebas.

En `T-5.09` la CI publica el contrato:

- `.github/workflows/ci.yml` restaura, compila con `-warnaserror`, ejecuta las pruebas con cobertura y revisa paquetes vulnerables en `windows-latest`.
- `scripts/export-openapi.ps1` levanta `HomeInventory.Api.TestHost` sin endpoints de prueba, espera `/api/v1/health` y descarga `/openapi/v1.json` en `contract/openapi.json`.
- El workflow sube el contrato como artefacto `openapi` y la cobertura como artefacto `cobertura` en cada push y PR.

En `T-6.03` el móvil consume ese contrato (ADR-019):

- El repo móvil guarda la copia en `contract/openapi.json` y genera el cliente con Kiota; el código generado vive en `src/HomeInventory.Mobile/ApiClient/Generated/` y no se edita a mano.
- `HomeInventoryApiClientFactory` crea el cliente sobre un `HttpClient` con nombre (`home-inventory-api`) configurado con `AddStandardResilienceHandler`: dos reintentos con espera creciente, 8 s por intento y 25 s en total.
- `ApiConnectionService` consulta `GET /api/v1/health` con el cliente generado y traduce los fallos: dirección ausente o inválida, PC inalcanzable, tiempo agotado, respuesta inesperada y `ProblemDetails` con código de estado. Nunca propaga excepciones de red.
- La pantalla de Ajustes muestra el mensaje y el botón «Probar conexión»/«Reintentar»; la dirección se configura en la pantalla de conexión (T-6.04).
- Pruebas: 30 en el repo móvil (6 de T-6.02 y 24 de T-6.03) con un handler HTTP falso; cobertura del 100 % del código propio; el generado se excluye.

En `T-6.04` el móvil completa la sesión:

- `/auth/login` y `/auth/refresh` declaran `AuthSessionDto` en OpenAPI; el contrato regenerado permite que Kiota genere tipos con los tokens y el usuario.
- `AuthService` inicia sesión, restaura la sesión guardada sin red, renueva el access token 30 s antes de vencer y cierra sesión con aviso al servidor de mejor esfuerzo. Un 401 se traduce a «Usuario o contraseña incorrectos» y un 429 a «Demasiados intentos».
- `SecureStorageSessionStore` guarda la sesión completa (tokens y usuario) en `SecureStorage`, que en Android usa el Keystore.
- `ApiAuthenticationProvider` añade `Authorization: Bearer` solo al host configurado.
- La app abre la pantalla de conexión al arrancar sin sesión; Ajustes permite cambiar de servidor y cerrar sesión.
- Pruebas: 104 en el repo móvil (74 de T-6.04) y 95,48 % de cobertura del código propio.

**Disponibilidad actual del cliente:** los párrafos T-6.03 y T-6.04 anteriores son parte del historial documentado. Al 2026-12-04, el checkout de `home-inventory-mobile` no contiene proyectos, código, pruebas ni una copia versionada de `contract/openapi.json`; estos resultados no son reproducibles desde el workspace actual. El servidor y la API de este repositorio sí se compilan y prueban desde `HomeInventory.sln`.

## 13. Documentos relacionados

02 Arquitectura · 04 Aplicación · 08 Móvil · 10 Seguridad
