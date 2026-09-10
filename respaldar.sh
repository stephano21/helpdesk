#!/usr/bin/env bash
# Respalda la base de datos y los archivos de Custodia.
# Uso:  ./respaldar.sh  [carpeta-destino]
set -euo pipefail

DESTINO="${1:-backups}"
FECHA=$(date +%Y-%m-%d_%H%M)
DIR="$DESTINO/$FECHA"
PROYECTO=$(cd "$(dirname "$0")" && pwd)

cd "$PROYECTO"
mkdir -p "$DIR"

if ! docker exec helpdesk-postgres pg_isready -U helpdesk -d helpdesk >/dev/null 2>&1; then
  echo "Postgres no responde. Levántelo con: docker compose up -d postgres" >&2
  exit 1
fi

echo "Respaldando en $DIR"

docker exec helpdesk-postgres pg_dump -U helpdesk -d helpdesk -Fc --no-owner --no-privileges > "$DIR/helpdesk.dump"
docker exec helpdesk-postgres pg_dump -U helpdesk -d helpdesk --no-owner --no-privileges | gzip > "$DIR/helpdesk.sql.gz"

docker run --rm -v helpdesk_storage-data:/data -v "$PROYECTO/$DIR":/backup alpine \
  tar czf /backup/archivos.tar.gz -C /data .

# El .env viaja sin las claves: guárdelas aparte.
[ -f .env ] && sed -E 's/^(JWT_KEY|ENCRYPTION_KEY|ADMIN_PASSWORD|POSTGRES_PASSWORD)=.*/\1=<<REEMPLACE CON EL VALOR REAL>>/' .env > "$DIR/env.plantilla"

# Comprobación: un dump que no se puede leer no es un respaldo.
docker cp "$DIR/helpdesk.dump" helpdesk-postgres:/tmp/verificar.dump >/dev/null
TABLAS=$(docker exec helpdesk-postgres pg_restore -l /tmp/verificar.dump | grep -c "TABLE DATA" || true)
docker exec helpdesk-postgres rm -f /tmp/verificar.dump
tar tzf "$DIR/archivos.tar.gz" >/dev/null

echo "Listo: $TABLAS tablas con datos y $(tar tzf "$DIR/archivos.tar.gz" | grep -c '[^/]$') archivos."
du -sh "$DIR"
