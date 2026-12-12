#!/bin/sh
# Genera los secretos del servidor (T-15.03). No los sobrescribe si ya existen:
# cambiar la clave de datos dejaría ilegibles las fotos y los ajustes del bot.
set -eu
cd "$(dirname "$0")"
mkdir -p secrets backups
chmod 700 secrets

if [ ! -s secrets/postgres_password ]; then
  openssl rand -base64 33 | tr -d '\n/+=' > secrets/postgres_password
  echo "Contraseña de PostgreSQL creada en secrets/postgres_password."
else
  echo "secrets/postgres_password ya existe; no se cambió."
fi

if [ ! -s secrets/data_key ]; then
  openssl rand -base64 32 | tr -d '\n' > secrets/data_key
  echo "Clave de datos creada en secrets/data_key."
else
  echo "secrets/data_key ya existe; no se cambió."
fi

# Docker Compose monta estos archivos con los permisos del host y el contenedor
# `server` corre como el usuario sin privilegios `app`: con 600 no podría leerlos
# y se reiniciaría en bucle. Los archivos quedan en 644; en el host los protege
# la carpeta `secrets` con 700, que nadie más que el dueño puede abrir.
chmod 644 secrets/postgres_password secrets/data_key
echo
echo "Copia estos dos valores en la app de escritorio (Seguridad y respaldo > Ubicación de los datos)"
echo "y guárdalos también en un lugar seguro: sin la clave de datos no se pueden leer las fotos."
