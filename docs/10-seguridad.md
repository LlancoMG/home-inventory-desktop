# 10 · Seguridad y privacidad

*Proyecto Inventario del Hogar · Documento 10 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Enfoque

Los datos de hoy son poco sensibles y el uso es personal, así que la seguridad **no es la prioridad inicial**. Aun así, se deciden desde el inicio las piezas difíciles de cambiar después (cifrado, identificadores, aislamiento por hogar, autenticación) para no tener problemas si el proyecto se comercializa. El resto se refuerza en la fase F11.

## 2. Qué se protege y de quién

| Activo | Amenaza | Medida principal |
|---|---|---|
| Archivo de la base y fotos en el disco | Robo o copia del disco o de un respaldo | Cifrado SQLCipher y AES-GCM |
| Cuentas | Contraseñas débiles o adivinadas | Hash seguro y bloqueo por intentos |
| Acceso remoto | Conexiones entrantes a la PC | No hay API ni puertos abiertos; solo conexiones salientes del asistente (ADR-024) |
| Datos entre hogares (futuro) | Ver datos de otro hogar | Filtro global por `HouseholdId` y pruebas |
| Claves y secretos | Filtración en el repositorio | Nunca en el código; DPAPI y variables de entorno |
| Token del bot y clave de Gemini | Uso indebido, filtración o cobro inesperado | DPAPI, máscara en la interfaz, rotación y límites de uso |
| Fotos enviadas al asistente | Salida de imágenes a Telegram y Gemini | Aviso y opt-in, reencuadre sin metadatos, descarte al terminar |

## 3. Medidas desde el inicio (F1 a F5)

- **Base cifrada** con SQLCipher (AES-256) y clave aleatoria protegida con DPAPI.
- **Fotos cifradas** con AES-256-GCM; la interfaz no expone rutas internas del disco.
- **Clave de recuperación** exportable, con aviso claro de qué pasa si se pierde.
- `MasterKeyManager` genera 32 bytes aleatorios, los protege con DPAPI en el ámbito del usuario actual y permite exportar/importar una clave de recuperación Base64. La clave protegida se guarda en `master.key.dpapi`; nunca se registra ni se incluye en el repositorio.
- **Cuentas:** PBKDF2-HMAC-SHA256 con sal aleatoria y formato versionado, política de contraseña mínima (8 caracteres, letra y número) y bloqueo temporal de 15 minutos tras 5 intentos fallidos. No se usa ASP.NET Core Identity.
- **Sesiones remotas retiradas:** los JWT, los tokens de refresco, la clave de firma `jwt-signing.key.dpapi` y la limitación de tasa de `/auth` existían solo para la API del móvil y se eliminaron con ella (ADR-024). Una instalación previa puede conservar el archivo `jwt-signing.key.dpapi` junto a la base; ya no se lee y se puede borrar.
- **Aislamiento por hogar:** filtro global de EF Core y comprobación en cada caso de uso.
- **Autoría:** `AppDbContext` sella `CreatedByUserId` y `UpdatedByUserId` con el usuario de la sesión en cada alta o modificación; la sesión real reemplaza al usuario local fijo.
- **Validación de toda entrada** con FluentValidation; consultas parametrizadas de EF Core (sin SQL armado a mano).
- **Red:** la app no escucha conexiones entrantes ni abre puertos; solo el asistente inicia conexiones HTTPS salientes a Telegram y Gemini (documento 06).
- **Secretos:** contraseñas, tokens y claves nunca se guardan en Git; los del asistente se protegen con DPAPI (sección 5).
- **Registros:** Serilog sin datos sensibles (jamás contraseñas, tokens ni claves).

## 4. Medidas posteriores (F11)

| Medida | Detalle |
|---|---|
| Respaldos automáticos cifrados | Base y fotos hacia disco externo o nube, con restauración probada |
| Roles | Administrador, Editor y Solo lectura, aplicados en cada caso de uso |
| Auditoría completa | Quién cambió qué y cuándo, con visor |
| Análisis de dependencias | Implementado en `T-11.05` (2026-12-10): la CI falla si `dotnet list package --vulnerable --include-transitive` encuentra algún paquete vulnerable, y Dependabot propone cada semana actualizaciones de NuGet y de Actions |
| Cabeceras de seguridad HTTP | No aplica desde ADR-024: la app no expone API HTTP ni abre puertos (decisión del usuario, 2026-12-10) |
| Autenticación en dos pasos (TOTP) | Retirada por decisión del usuario (T-11.06, 2026-12-10); passkeys quedan como idea futura |
| Revocación de sesiones y dispositivos | Cerrar sesión remota |

**Implementado en `T-11.01` (2026-12-10): revisión del cifrado de fotos y rotación de clave.**

- Revisión: cada archivo usa AES-256-GCM con nonce aleatorio de 12 bytes y etiqueta de 16 (`nonce ‖ etiqueta ‖ texto cifrado`), lo que autentica el contenido. Se corrigió: escritura con temporal y reemplazo (un corte no deja fotos truncadas), rutas que vienen de la base aceptadas solo dentro de la carpeta de datos (un registro alterado con `..` o una ruta absoluta ya no lee ni borra archivos ajenos) y el formato quedó en un solo lugar (`PhotoCipher`). Queda como límite conocido que el archivo no se liga a su ruta (sin datos asociados en GCM): cambiarlo exigiría un formato nuevo y no protege contra nada que no permita ya el acceso al disco con la sesión del usuario.
- Rotación (`MasterKeyRotation`): el usuario la pide desde «Seguridad y respaldo» y se aplica al iniciar, antes de abrir la base. Pasos: copia de la clave actual (todavía protegida con DPAPI), clave nueva y copia de la base en `key-rotation/`; fotos re-cifradas una por una; `PRAGMA rekey` de SQLCipher; recién al final se guarda la clave nueva con DPAPI (temporal y reemplazo) y se borra `key-rotation/`. Si el proceso se corta, el próximo inicio lo retoma: cada foto se prueba primero con la clave nueva y la base también. Si un paso falla, las fotos vuelven a la clave anterior, la base se revierte (o se restaura la copia) y se conserva la clave vieja. Las fotos dañadas no bloquean la rotación: se cuentan y se dejan como están.
- Después de rotar, la clave de recuperación anterior deja de servir: la app avisa y el panel permite exportar la nueva a un archivo de texto elegido por el usuario.

**Implementado en `T-11.02` (2026-12-10): respaldos automáticos cifrados y restauración probada.**

- Contenido: un `.zip` (`inventario-respaldo-AAAAMMDD-HHMMSS.zip`) con la base copiada con la API de respaldo de SQLite (el destino se abre con la misma clave, así que sigue cifrado con SQLCipher), las fotos ya cifradas con AES-GCM, `household.id` y `manifest.json` con el SHA-256 de cada archivo y la huella de la clave (HMAC-SHA256 truncado, no permite recuperar la clave). El zip no agrega cifrado propio: sin la clave de esta PC o la clave de recuperación no se lee nada.
- Verificación: cada respaldo se comprueba al crearlo como si se fuera a restaurar (hashes, apertura con la clave e `integrity_check`). Si falla, no cuenta como último respaldo y el error queda visible en el panel.
- Automático: una vez por día si está activo (por defecto sí), revisado cada hora; se guardan los 7 más recientes de la carpeta elegida. Conviene un disco externo o una carpeta sincronizada; la carpeta por defecto (`backups` dentro de la carpeta de datos) no protege si se pierde el disco. Tras cambiar la clave se fuerza un respaldo nuevo, porque los anteriores solo abren con la clave vieja.
- Restauración: se pide desde el panel, se verifica y se aplica al iniciar, antes de abrir la base. El pedido se guarda con DPAPI porque puede llevar la clave de recuperación de un respaldo de otra PC, que se importa al restaurar. Antes de reemplazar nada se guarda una copia de los datos actuales en `restore-safety` (si la base actual está dañada, se copian los archivos tal cual). Las rutas del zip se aceptan solo dentro de la carpeta de extracción.

**Implementado en `T-11.03` (2026-12-10): roles.**

| Rol | Puede |
|---|---|
| Administrador | Todo: inventario, cuentas y roles, datos del hogar, respaldos, clave de cifrado y auditoría |
| Editor | Consultar y modificar el inventario, préstamos, avisos y sus preferencias |
| Solo lectura | Consultar; guardar sus preferencias, el estado de sus avisos y su contraseña |

- El control está en la persistencia y no solo en la interfaz: `AppDbContext` lee de la base el rol de la cuenta de la sesión en cada guardado y rechaza cualquier cambio que el rol no permita. Así lo cumplen todos los casos de uso, incluido el asistente de Telegram cuando el chat está vinculado a una cuenta de solo lectura. Un cambio de rol rige desde el próximo guardado.
- Las operaciones de administración (`ChangeUserRole`, `UpdateHousehold`) piden Administrador en el caso de uso, y el panel «Seguridad y respaldo» solo se abre con esa cuenta. El hogar no puede quedar sin administradores.
- Las cuentas creadas antes de los roles quedaron como Administrador para no perder permisos; la primera cuenta de un hogar nuevo también. Las siguientes se crean como Editor y un administrador puede cambiarlas. Un administrador también puede crear desde el panel la cuenta de otra persona con su rol (por ejemplo Solo lectura); `RegisterUserHandler` rechaza elegir el rol si quien lo pide no es administrador.
- Desde `T-11.07` (2026-12-11) un administrador puede restablecer la contraseña de otra cuenta y corregir su nombre visible (`UpdateUserProfileHandler`, CU-78). La contraseña nueva cumple la misma política que el alta, se guarda con PBKDF2 y quita el bloqueo por intentos; la auditoría anota el cambio a nombre del administrador con «(cambiada)», sin la contraseña ni el hash. La propia contraseña no se restablece así: se cambia con la actual (CU-73). No cambia roles, así que no puede dejar al hogar sin administradores.
- Desde `T-11.07` el inicio de sesión solo ofrece «Crear cuenta» con la base vacía, para la primera cuenta (que es Administrador). Con al menos una cuenta, ese enlace no se muestra, la ventana de registro se niega a crear otra y las cuentas nuevas las crea un administrador desde «Cuentas y roles».

**Implementado en `T-11.04` (2026-12-10): auditoría.**

- Cada guardado deja un registro en `audit_entries` con la cuenta, la entidad, la acción y los campos cambiados (antes y después, recortados a 200 caracteres). Se escribe en la misma transacción que el cambio: si el guardado falla o el rol lo rechaza, no queda registro.
- Nunca se guarda una contraseña ni su hash: el cambio de contraseña se anota como «(cambiada)». Los inicios de sesión y los avisos no generan registros.
- Solo un administrador puede ver la auditoría (caso de uso y panel). Los registros viajan dentro de la base cifrada y de los respaldos.

## 5. Asistente por Telegram (F14, implementado)

El asistente amplía la superficie de ataque: recibe mensajes de una red externa y envía fotos a un proveedor de IA. Se aplican estas reglas desde la primera versión.

- **Credenciales:** el token del bot y la clave de Gemini se guardan cifrados con DPAPI en el perfil de Windows (`assistant-telegram.token.dpapi` y `assistant-gemini.key.dpapi`), se muestran enmascarados, se pueden reemplazar y nunca se registran, ni se incluyen en el repositorio, ni se pasan por parámetros de línea de comandos. La rotación se hace desde BotFather y Google AI Studio.
- **Lista blanca:** solo responden los usuarios y chats autorizados. El alta usa un código de vinculación de 6 dígitos, válido 10 minutos, de un solo uso y limitado a 5 intentos por minuto. Por defecto se aceptan chats privados; los grupos requieren habilitación explícita y mención al bot.
- **Autoría:** cada chat se vincula a una cuenta del hogar. Si no hay vínculo, se usa la cuenta de la sesión de escritorio y se registra el chat en la auditoría local.- **Confirmación obligatoria:** ninguna escritura ocurre sin un resumen previo con nombre, cantidad y destino, y una acción explícita del usuario. Los botones usan tokens opacos, vencen a los 10 minutos y son de un solo uso; `update_id` evita reprocesar mensajes. Las consultas tampoco exponen identificadores internos: la selección de una coincidencia usa un token de sesión en memoria, vence a los 10 minutos y se reemplaza al hacer otra consulta en el mismo chat.
- **Modelo no confiable:** la salida de Gemini se valida contra un esquema cerrado. No puede elegir identificadores internos, ejecutar consultas, agregar campos libres ni saltar la confirmación. El texto de una etiqueta o de la foto se trata como dato, no como instrucción.
- **Fotos:** se descargan a memoria con límite de tamaño, se decodifican y recodifican con SkiaSharp para quitar EXIF/GPS, se envían a Gemini solo para el análisis y se descartan en `finally`, junto con cualquier temporal. No se guardan como adjuntos salvo una decisión futura.
- **Alta por texto y comidas:** el alta por frase sigue el mismo resumen y la misma confirmación obligatoria que la foto; los datos opcionales se aplican de a uno y solo después de guardar. Para sugerir comidas se envían a Gemini únicamente nombre, cantidad, unidad y vencimiento de hasta 80 alimentos de categorías afines; no viajan fotos, rutas, identificadores internos ni el resto del inventario, y la respuesta no puede escribir en la base.
- **Privacidad:** Telegram no ofrece cifrado de extremo a extremo en los chats de bots y Gemini recibe la imagen y el texto. En grupos, la respuesta es visible para todos los miembros; se recomienda usar chats privados. La función es opt-in, se avisa en Ajustes y se puede desactivar. Sin Internet, sin cuota o con el bot apagado, la app sigue funcionando y quedan los comandos y la búsqueda local.
- **Límites:** 20 mensajes por minuto y 200 por día por usuario; 10 fotos por día; 2 llamadas simultáneas a Gemini; 10 s para envíos y descargas de Telegram, hasta 50 s para cada `getUpdates` de long polling, y 30 s para Gemini. Los `429` se reintentan con espera creciente y luego se informa la cuota agotada.
- **Registros:** sin tokens, claves, imágenes ni texto completo. `assistant.audit.jsonl` registra chat, usuario, cuenta vinculada, acción, resultado y duración para auditar el uso; rota a `.1` al llegar a 2 MB. Los errores de red no se propagan a la interfaz.

Implementado en `T-14.06` (2026-12-07): `DpapiAssistantSecretStore` aplica DPAPI con entropía distinta para el token y la clave y escribe con archivo temporal; `AssistantSecretRules` valida formato y enmascara solo los últimos cuatro caracteres; `JsonAssistantAccessStore` persiste la lista blanca sin secretos; `AssistantPairingService` usa `RandomNumberGenerator`, vence a los 10 minutos y limita intentos por chat y usuario; `AssistantMessageGuard` no revela si un chat existe cuando el remitente no coincide; `AssistantRateLimiter` y `FileAssistantAuditLog` viven en memoria y en disco local respectivamente. `AssistantHostService` se detiene ante `409` o token inválido, y asigna la autoría con la cuenta vinculada o la de sesión.

Implementado en `T-14.08` (2026-12-08): `AssistantTextLoadPlanner` no interpreta como alta las frases que no lo son y `AssistantTextLoadHandler` exige la confirmación antes de crear el artículo; los seis datos opcionales se aplican después con casos de uso acotados. `AssistantMealHandler` filtra los alimentos por categorías afines, descarta los que no tienen stock y envía al modelo solo nombre, cantidad, unidad y vencimiento, con la misma validación de esquema, límites y reintentos. `GeminiAssistantModel.SuggestMealsAsync` no recibe ubicaciones ni identificadores y sus resultados no se persisten.

## 5 bis. Modo nube (T-15.03, implementado)

- **Transporte:** PostgreSQL acepta conexiones externas solo con TLS 1.2 o superior y SCRAM-SHA-256; cualquier otra conexión externa se rechaza en `pg_hba.conf`. Si se elige el certificado de la CA propia del servidor, la PC lo verifica con `VerifyFull`; si no, solo cifra (`Require`) y Ajustes lo advierte.
- **Clave de datos de la nube (AES-256):**
  - Cifra con AES-GCM las fotos (`photo_blobs`), el token del bot, la clave de Gemini y el código de vinculación (`app_settings`).
  - En el servidor llega como Docker secret; en la PC se guarda con DPAPI (`data-location.dpapi`), junto con la contraseña de PostgreSQL.
  - Una marca cifrada (`cloud.key_check`) detecta una clave equivocada antes de escribir nada.
- **Datos sin cifrado propio:** el resto de la base no se cifra a nivel de aplicación. Se recomienda un disco cifrado en la VM.
- **Respaldos:** el servicio `backup` hace un `pg_dump` diario y conserva 7 días.
- **Migración entre local y nube:** solo la hace un administrador, con confirmación. No borra el origen, no genera auditoría falsa y no registra secretos.
- **Asistente:** el bot del servidor aplica las mismas reglas (lista blanca, límites y confirmaciones). La PC deja de hacer long polling para no competir con él.

## 6. Si el proyecto se comercializa

Qué cambiaría: servidor en la nube con HTTPS propio y proveedor de identidad; PostgreSQL con cifrado y copias gestionadas; separación estricta entre hogares con pruebas dedicadas; términos de uso y política de privacidad; cumplimiento de la normativa de protección de datos personales aplicable (en Argentina, la Ley 25.326; consultar con un profesional); revisión de seguridad externa. El diseño actual evita reescrituras en estos puntos.

**Implementado en T-15.04 (2026-12-11): multihogar y borradores legales.**

- **Varios hogares por instalación:** la misma base (local o en la nube) guarda varios hogares. Un administrador crea uno nuevo desde «Seguridad y respaldo → Hogares»; nace vacío, con las categorías del sistema y con una copia de su cuenta como administradora (mismo usuario y hash de contraseña). Una persona «pertenece» a varios hogares cuando tiene una cuenta con el mismo usuario en cada uno; cada cuenta tiene su propio rol.
- **Cambio de hogar:** en el inicio de sesión aparece un selector cuando hay más de un hogar; con la sesión abierta, el cambio reinicia la app y pide iniciar sesión de nuevo. Solo se ofrecen los hogares donde existe la cuenta. El hogar elegido se recuerda (`household.id` en local, `data-location.dpapi` en la nube).
- **Aislamiento:** sigue el filtro de hogar de cada consulta (`AppDbContext`) y el `household_id` del índice de búsqueda. Las pruebas `HouseholdIsolationTests` verifican que un hogar no ve artículos, espacios, búsqueda, notificaciones, auditoría ni adjuntos de otro, en ambos sentidos.
- **Bot por hogar:** cada hogar tiene su propio token, clave de Gemini, chats autorizados, código de vinculación y registro (en local, en `households/<hogar>/assistant/`; en la nube, con claves `household/<hogar>/` en `app_settings`). Ningún hogar ve la configuración de otro. En local corre el bot del hogar abierto; en la nube, el de todos los hogares. Al actualizar, los ajustes anteriores pasan al hogar original.
- **Eliminar un hogar:** un administrador de ese hogar lo elimina desde «Hogares». Es un borrado lógico (queda en la base y en la auditoría) y no se permite con el último hogar; si era el abierto, la app abre otro y se reinicia.
- **Sin datos de ejemplo:** la app ya no carga artículos de prueba, ni en la primera instalación ni en hogares nuevos.
- **Legales:** borradores de [términos de uso](legal/terminos-de-uso.md) y [política de privacidad](legal/politica-de-privacidad.md) según la Ley 25.326. No están vigentes: requieren revisión profesional antes de comercializar.

## 7. Lista de verificación por cambio

- [ ] No hay secretos ni datos reales en el código, pruebas o registros.
- [ ] Toda consulta está limitada al hogar del usuario.
- [ ] Las entradas externas se validan.
- [ ] No se desactivó ni debilitó el cifrado.
- [ ] Las dependencias nuevas fueron aprobadas y revisadas.
- [ ] El asistente solo responde a la lista blanca y no escribe sin confirmación.
- [ ] Las fotos se descartan y no quedan en registros, base ni temporales.
- [ ] Los límites de uso y la rotación de credenciales están definidos.

## 8. Documentos relacionados

05 Datos · 06 Conectividad · 12 DevOps · 14 Reglas para agentes
