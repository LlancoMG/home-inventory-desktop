# 10 · Seguridad y privacidad

*Proyecto Inventario del Hogar · Documento 10 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Enfoque

Los datos de hoy son poco sensibles y el uso es personal, así que la seguridad **no es la prioridad inicial**. Aun así, se deciden desde el inicio las piezas difíciles de cambiar después (cifrado, identificadores, aislamiento por hogar, autenticación) para no tener problemas si el proyecto se comercializa. El resto se refuerza en la fase F11.

## 2. Qué se protege y de quién

| Activo | Amenaza | Medida principal |
|---|---|---|
| Archivo de la base y fotos en el disco | Robo o copia del disco o de un respaldo | Cifrado SQLCipher y AES-GCM |
| Cuentas | Contraseñas débiles o adivinadas | Hash seguro, bloqueo por intentos, limitación de tasa |
| Tráfico celular ↔ PC | Intercepción en redes ajenas | Tailscale (WireGuard) más HTTPS |
| Datos entre hogares (futuro) | Ver datos de otro hogar | Filtro global por `HouseholdId` y pruebas |
| Claves y secretos | Filtración en el repositorio | Nunca en el código; DPAPI y variables de entorno |

## 3. Medidas desde el inicio (F1 a F5)

- **Base cifrada** con SQLCipher (AES-256) y clave aleatoria protegida con DPAPI.
- **Fotos cifradas** con AES-256-GCM.
- **Clave de recuperación** exportable, con aviso claro de qué pasa si se pierde.
- `MasterKeyManager` genera 32 bytes aleatorios, los protege con DPAPI en el ámbito del usuario actual y permite exportar/importar una clave de recuperación Base64. La clave protegida se guarda en `master.key.dpapi`; nunca se registra ni se incluye en el repositorio.
- **Cuentas:** ASP.NET Core Identity (hash con PBKDF2 y sal), política de contraseña mínima, bloqueo temporal tras intentos fallidos.
- **Sesiones:** JWT de 15 minutos y token de refresco rotativo; tokens del móvil en `SecureStorage`.
- **Aislamiento por hogar:** filtro global de EF Core y comprobación en cada caso de uso.
- **Validación de toda entrada** con FluentValidation; consultas parametrizadas de EF Core (sin SQL armado a mano).
- **Red:** sin abrir puertos del router; Tailscale y firewall restringido; HTTPS obligatorio para el móvil.
- **Secretos:** `user-secrets` en desarrollo; nunca claves, contraseñas ni tokens en Git.
- **Registros:** Serilog sin datos sensibles (jamás contraseñas, tokens ni claves).

## 4. Medidas posteriores (F11)

| Medida | Detalle |
|---|---|
| Respaldos automáticos cifrados | Base y fotos hacia disco externo o nube, con restauración probada |
| Roles | Administrador, Editor y Solo lectura, aplicados en cada endpoint y caso de uso |
| Auditoría completa | Quién cambió qué y cuándo, con visor |
| Limitación de tasa y cabeceras de seguridad | En toda la API |
| Análisis de dependencias | `dotnet list package --vulnerable` y Dependabot en CI |
| Autenticación en dos pasos (TOTP) | Opcional; passkeys como idea futura |
| Revocación de sesiones y dispositivos | Cerrar sesión remota |

## 5. Si el proyecto se comercializa

Qué cambiaría: servidor en la nube con HTTPS propio y proveedor de identidad; PostgreSQL con cifrado y copias gestionadas; separación estricta entre hogares con pruebas dedicadas; términos de uso y política de privacidad; cumplimiento de la normativa de protección de datos personales aplicable (en Argentina, la Ley 25.326; consultar con un profesional); revisión de seguridad externa. El diseño actual evita reescrituras en estos puntos.

## 6. Lista de verificación por cambio

- [ ] No hay secretos ni datos reales en el código, pruebas o registros.
- [ ] Toda consulta está limitada al hogar del usuario.
- [ ] Las entradas externas se validan.
- [ ] No se desactivó ni debilitó el cifrado.
- [ ] Las dependencias nuevas fueron aprobadas y revisadas.

## 7. Documentos relacionados

05 Datos · 06 API · 12 DevOps · 14 Reglas para agentes
