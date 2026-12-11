# Política de privacidad — Inventario del Hogar

> **BORRADOR (T-15.04).** Este texto no es asesoramiento legal ni está vigente. Antes de ofrecer la app a terceros, un profesional debe revisarlo y completarlo según la Ley 25.326 de Protección de los Datos Personales (Argentina), su decreto reglamentario 1558/2001 y las disposiciones de la Agencia de Acceso a la Información Pública (AAIP). Los campos entre corchetes los completa el responsable.

Última actualización: [fecha]

## 1. Responsable

[Nombre o razón social], [CUIT], con domicilio en [domicilio], es responsable de la base de datos. Contacto para temas de privacidad: [correo].

## 2. Qué datos se tratan

| Dato | Para qué | Dónde se guarda |
|---|---|---|
| Nombre de usuario, nombre visible y contraseña (solo su hash PBKDF2) | Iniciar sesión y separar permisos por rol | Base del hogar |
| Inventario: espacios, artículos, lotes, vencimientos, fotos, préstamos y contactos que carga el usuario | Prestar el servicio | Base del hogar |
| Registro de auditoría (quién cambió qué y cuándo) | Seguridad y trazabilidad dentro del hogar | Base del hogar |
| Identificador de Telegram de quien usa el asistente | Permitir solo a las personas vinculadas | Ajustes del asistente |
| Mensajes y fotos enviados al asistente | Responder la consulta y proponer cambios | Se procesan y se descartan; no se guardan |

No se piden datos sensibles (art. 2 de la Ley 25.326). Se recomienda no cargarlos en notas ni descripciones.

## 3. Dónde están los datos

- **Modo local:** en la PC del usuario, cifrados con SQLCipher y AES-GCM. El responsable no tiene acceso.
- **Modo nube:** en un servidor PostgreSQL [propio del usuario / operado por el responsable en (proveedor y país)]. Las fotos y los secretos se cifran con una clave de datos que no sale del servidor ni de las PC vinculadas.
- **Varios hogares:** cada hogar tiene su propio inventario y sus propias cuentas. Una consulta nunca devuelve datos de otro hogar; esto se verifica con pruebas automáticas.

## 4. Terceros que reciben datos

- **Telegram** (Telegram Messenger Inc.): los mensajes del asistente viajan por su red.
- **Google Gemini** (Google LLC): recibe el texto y las fotos que el usuario envía al asistente, para interpretarlos. Es opcional y requiere la clave del propio usuario.

Ambos proveedores están fuera de Argentina. Al usar el asistente, el usuario consiente esta transferencia internacional (art. 12 de la Ley 25.326). [Revisar si hace falta un contrato o cláusulas modelo de la AAIP.]

No se venden ni se ceden datos con fines comerciales o publicitarios.

## 5. Conservación

Los datos se conservan mientras exista la cuenta o el hogar. Los respaldos de la nube se guardan [7] días. Al eliminar un hogar o una cuenta, [plazo y forma de borrado].

## 6. Derechos del titular

El titular puede pedir acceso, rectificación, actualización o supresión de sus datos escribiendo a [correo]. El acceso es gratuito a intervalos no menores a seis meses, salvo interés legítimo (art. 14). La rectificación o supresión se resuelve dentro de los cinco días hábiles (art. 16).

La AAIP, órgano de control de la Ley 25.326, atiende las denuncias y reclamos por incumplimiento de las normas de protección de datos personales.

## 7. Seguridad

Cifrado en reposo, TLS en tránsito, contraseñas con hash, roles por cuenta, auditoría y bloqueo por intentos fallidos. El detalle técnico está en el documento 10 de la documentación del proyecto.

## 8. Cambios

Los cambios se avisan dentro de la app antes de entrar en vigencia.

## Pendientes antes de publicar

- [ ] Revisión por un profesional.
- [ ] Inscripción de la base en el Registro Nacional de Bases de Datos, si corresponde (art. 21).
- [ ] Definir responsable, proveedor de la nube y plazos de borrado.
- [ ] Mostrar la política en la app y registrar la aceptación.
