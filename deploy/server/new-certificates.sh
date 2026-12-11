#!/bin/sh
# Crea una autoridad (CA) propia y el certificado TLS de PostgreSQL (T-15.03).
# Uso: ./new-certificates.sh <nombre-o-ip-publica>
# La app de escritorio verifica el servidor con certs/ca.crt (cópialo a la PC).
set -eu
cd "$(dirname "$0")"
if [ $# -ne 1 ]; then
  echo "Uso: $0 <nombre-o-ip-publica-del-servidor>" >&2
  exit 1
fi

host="$1"
case "$host" in
  *[!0-9.]*) san="DNS:$host" ;;
  *) san="IP:$host" ;;
esac

mkdir -p certs
if [ ! -s certs/ca.key ]; then
  openssl req -x509 -new -nodes -newkey rsa:3072 -days 3650 \
    -subj "/CN=Inventario del Hogar CA" -keyout certs/ca.key -out certs/ca.crt
fi

openssl req -new -nodes -newkey rsa:3072 -subj "/CN=$host" \
  -keyout certs/server.key -out certs/server.csr
printf 'subjectAltName=%s\nextendedKeyUsage=serverAuth\n' "$san" > certs/server.ext
openssl x509 -req -in certs/server.csr -CA certs/ca.crt -CAkey certs/ca.key -CAcreateserial \
  -days 825 -extfile certs/server.ext -out certs/server.crt
rm -f certs/server.csr certs/server.ext

# PostgreSQL exige que la clave sea del usuario postgres (uid 999 en la imagen) y privada.
chmod 600 certs/server.key certs/ca.key
if [ "$(id -u)" -eq 0 ]; then
  chown 999:999 certs/server.key
else
  sudo chown 999:999 certs/server.key
fi

echo "Listo. Copia certs/ca.crt a la PC y elígelo en la app como certificado de la autoridad."
