# 16 · Servidor en la nube (Docker y PostgreSQL)

*Proyecto Inventario del Hogar · Documento 16 · v0.1 · 11 de diciembre de 2026*

## 1. Qué es

El modo nube (T-15.03, ADR-026) guarda los datos en PostgreSQL dentro de Docker. Con los datos en la nube:

- **El asistente de Telegram y los avisos funcionan las 24 horas**, aunque la PC esté apagada.
- La app de escritorio se conecta directo a la base, siempre con TLS.

Se puede pasar de la PC a la nube y volver cuando se quiera. En cada cambio se copian todos los datos, las fotos y los ajustes del asistente.

| Servicio | Qué hace | Puertos |
|---|---|---|
| `postgres` | Base de datos (PostgreSQL 17), solo TLS desde fuera de Docker | 5432 público |
| `server` | `HomeInventory.Server`: bot de Telegram, avisos y sincronización de Ajustes | ninguno |
| `backup` | `pg_dump` diario en `deploy/server/backups`, conserva 7 días | ninguno |

## 2. Requisitos

Cualquier máquina Linux con Docker y Docker Compose. La opción gratuita recomendada es una VM **Oracle Cloud Always Free** (Ampere A1, Ubuntu); también sirve un equipo de la casa siempre encendido.

1. Crea la VM y anota su IP pública (o asígnale un nombre DNS).
2. Abre el puerto **5432/TCP** en la «Security List» de la red virtual y en el firewall de la VM (`sudo iptables -I INPUT -p tcp --dport 5432 -j ACCEPT` y guardarlo, o `ufw allow 5432/tcp`).
3. Instala Docker (`curl -fsSL https://get.docker.com | sh`) y git.

## 3. Puesta en marcha

```sh
git clone <este repositorio>
cd home-inventory-desktop/deploy/server
./new-secrets.sh                        # contraseña de PostgreSQL y clave de datos
./new-certificates.sh 203.0.113.10      # IP o nombre público del servidor
docker compose up -d --build
docker compose logs -f server           # «Esperando a que la app de escritorio pase los datos a la nube»
```

- `secrets/`, `certs/` y `backups/` nunca van al repositorio (`deploy/server/.gitignore`).
- `new-secrets.sh` deja la carpeta `secrets/` en 700 y sus archivos en 644. El contenedor `server` corre con el usuario sin privilegios `app` y necesita leerlos; en el host los protege la carpeta. Si el `server` queda en `Restarting` con `Access to the path '/run/secrets/postgres_password' is denied`, ejecuta de nuevo `./new-secrets.sh` (no cambia los valores, solo los permisos) y luego `docker compose restart server`.
- Guarda `secrets/data_key` en un lugar seguro: **sin esa clave no se pueden leer las fotos ni los ajustes del bot que están en la nube**.

## 4. Pasar los datos a la nube (app de escritorio)

1. Copia `deploy/server/certs/ca.crt` a la PC (por ejemplo, con `scp`).
2. En la app, abre **Seguridad y respaldo › Ubicación de los datos** (solo administradores) y completa:
   - servidor y puerto;
   - base `home_inventory` y usuario `home_inventory`;
   - la contraseña de `secrets/postgres_password`;
   - la clave de `secrets/data_key`;
   - el certificado `ca.crt`.
3. Pulsa **Probar conexión** y luego **Pasar a la nube**. La app guarda su propia copia del certificado (`cloud-ca.crt` en la carpeta de datos), así que después se puede mover o borrar el `ca.crt` original. Si falta el certificado al iniciar, la app dice qué archivo no encuentra en lugar de informar que la nube no responde. Si la nube ya tiene datos (por ejemplo, de un cambio anterior), la app pregunta si usarlos o reemplazarlos.
4. La app se reinicia trabajando contra la nube. La barra muestra «Asistente: en el servidor».

En modo nube:

- **Ajustes › Asistente** sigue funcionando igual: token, clave, modelo, chats y código de vinculación se guardan en la base y el servidor los toma en unos 5 segundos.
- **Un bot por hogar (T-15.04):** cada hogar configura su propio bot de Telegram (token de BotFather) y su clave de Gemini, y solo ve los suyos. El servidor corre a la vez el bot de cada hogar que tenga token, suma el de un hogar nuevo y apaga el de uno eliminado sin reiniciarse. Dos hogares no pueden compartir el mismo token: Telegram admite un solo lector por bot. Un mismo bot sí atiende a varias personas del hogar, cada una desde su celular, vinculándose con su código.
- **Actualización desde la versión con un solo bot:** al arrancar, los ajustes del bot anterior pasan al hogar que lo usaba (`server.household_id`); sus registros, a `households/<hogar>/assistant/` dentro de la carpeta de datos.
- La PC no evalúa alertas ni hace respaldos locales; lo hace el servidor.
- Si la nube no responde al abrir la app, se puede reintentar, abrir la copia de la PC solo por esa vez o salir.

## 5. Volver a la PC

En **Ubicación de los datos**, pulsa **Volver a esta PC**:

- Los datos de la nube se copian a una base local nueva.
- La base local anterior se guarda como `inventory.before-local-AAAAMMDD-HHMMSS.db` en la carpeta de datos.
- La nube conserva sus datos.

Desde ese momento el bot vuelve a correr solo con la PC encendida. Si el contenedor `server` sigue activo, conviene detenerlo (`docker compose stop server`), porque Telegram admite un solo lector por bot.

## 6. Operación

| Tarea | Comando (en `deploy/server`) |
|---|---|
| Ver el estado | `docker compose ps` (el `server` informa *healthy* si escribe su latido) |
| Ver registros | `docker compose logs -f server` |
| Actualizar a una versión nueva | `git pull && docker compose up -d --build` |
| Actualizar PostgreSQL (parches) | `docker compose pull postgres && docker compose up -d` |
| Restaurar un respaldo | `docker compose exec -T postgres pg_restore -U home_inventory -d home_inventory --clean < backups/<archivo>.dump` |
| Renovar el certificado | `./new-certificates.sh <host> && docker compose restart postgres` |

## 7. Seguridad

- **Conexiones:** PostgreSQL solo acepta conexiones externas con TLS 1.2 o superior y SCRAM-SHA-256 (`postgres/pg_hba.conf`). El servidor y el respaldo usan la red interna de Docker.
- **Datos cifrados:** las fotos, el token del bot, la clave de Gemini y el código de vinculación se guardan cifrados con AES-GCM usando la clave de datos. El resto de la base no tiene cifrado propio: conviene usar un disco cifrado en la VM (en Oracle Cloud lo está por defecto).
- **Secretos:** la clave de datos y la contraseña nunca se registran. En la PC se guardan con DPAPI y en el servidor como Docker secrets.
- **Asistente:** las reglas del asistente (lista blanca, límites y confirmaciones) son las mismas que en la PC (documento 10, sección 5).

## 8. Documentos relacionados

05 Datos · 06 Conectividad · 10 Seguridad · 12 DevOps · ADR-026
