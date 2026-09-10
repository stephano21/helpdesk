#!/usr/bin/env bash
# Elimina del almacén los archivos que ya no referencia ninguna fila de la base.
# Por defecto sólo informa; con --aplicar los borra.
#
#   ./limpiar-huerfanos.sh            # muestra qué sobra
#   ./limpiar-huerfanos.sh --aplicar  # lo borra
set -euo pipefail

cd "$(dirname "$0")"
[ -f .env ] && set -a && . ./.env && set +a

APLICAR=${1:-}

# Lo que la base dice que existe.
docker exec -i helpdesk-postgres psql -U helpdesk -d helpdesk -tA <<'SQL' | grep -v '^$' | sed 's|\\|/|g' | sort > /tmp/_vivos.txt
SELECT "PdfPath" FROM actas WHERE "PdfPath" IS NOT NULL
UNION SELECT "SignedScanPath" FROM actas WHERE "SignedScanPath" IS NOT NULL
UNION SELECT "EmitterSignaturePath" FROM actas WHERE "EmitterSignaturePath" IS NOT NULL
UNION SELECT "ReceiverSignaturePath" FROM actas WHERE "ReceiverSignaturePath" IS NOT NULL
UNION SELECT "ImagePath" FROM saved_signatures
UNION SELECT "LogoPath" FROM companies WHERE "LogoPath" IS NOT NULL
UNION SELECT "StoragePath" FROM attachments;
SQL

if [ "${STORAGE_PROVIDER:-Local}" = "S3" ]; then
  # s3api con JSON: `s3 ls` parte los nombres que llevan espacios.
  docker run --rm -e AWS_ACCESS_KEY_ID="$S3_ACCESS_KEY_ID" -e AWS_SECRET_ACCESS_KEY="$S3_SECRET_ACCESS_KEY" \
    -e AWS_DEFAULT_REGION="$S3_REGION" amazon/aws-cli \
    s3api list-objects-v2 --bucket "$S3_BUCKET" --prefix "$S3_KEY_PREFIX/" --output json 2>/dev/null \
    | python3 -c "
import sys, json
d = json.load(sys.stdin)
p = '$S3_KEY_PREFIX/'
for o in d.get('Contents', []):
    print(o['Key'][len(p):])
" | sort > /tmp/_almacen.txt
else
  docker run --rm -v helpdesk_storage-data:/data alpine \
    sh -c 'cd /data && find . -type f | sed "s|^\./||"' | sort > /tmp/_almacen.txt
fi

FALTAN=$(comm -13 /tmp/_almacen.txt /tmp/_vivos.txt | grep -c '' || true)
comm -23 /tmp/_almacen.txt /tmp/_vivos.txt > /tmp/_huerfanos.txt
SOBRAN=$(grep -c '' /tmp/_huerfanos.txt || true)

echo "almacén: ${STORAGE_PROVIDER:-Local}"
echo "  referenciados por la base : $(grep -c '' /tmp/_vivos.txt)"
echo "  archivos en el almacén    : $(grep -c '' /tmp/_almacen.txt)"
echo "  huérfanos                 : $SOBRAN"
echo "  REFERENCIADOS QUE FALTAN  : $FALTAN"

# Un archivo referenciado que no está es un problema, no una limpieza: se aborta.
if [ "$FALTAN" -gt 0 ]; then
  echo
  echo "Hay archivos que la base espera y no están en el almacén. No se borra nada:" >&2
  comm -13 /tmp/_almacen.txt /tmp/_vivos.txt | sed 's/^/  /' >&2
  exit 1
fi

[ "$SOBRAN" -eq 0 ] && { echo "  nada que hacer"; exit 0; }

if [ "$APLICAR" != "--aplicar" ]; then
  echo
  echo "Se borrarían (ejecute con --aplicar):"
  head -20 /tmp/_huerfanos.txt | sed 's/^/  /'
  exit 0
fi

if [ "${STORAGE_PROVIDER:-Local}" = "S3" ]; then
  python3 - <<PY
import json, subprocess
claves = [l.rstrip("\n") for l in open("/tmp/_huerfanos.txt") if l.strip()]
objetos = [{"Key": f"$S3_KEY_PREFIX/{k}"} for k in claves]
for i in range(0, len(objetos), 100):
    lote = json.dumps({"Objects": objetos[i:i+100], "Quiet": True})
    subprocess.run(["docker","run","--rm",
        "-e",f"AWS_ACCESS_KEY_ID=$S3_ACCESS_KEY_ID",
        "-e",f"AWS_SECRET_ACCESS_KEY=$S3_SECRET_ACCESS_KEY",
        "-e",f"AWS_DEFAULT_REGION=$S3_REGION",
        "amazon/aws-cli","s3api","delete-objects","--bucket","$S3_BUCKET",
        "--delete", lote], check=True, capture_output=True)
print(f"  {len(objetos)} objetos eliminados")
PY
else
  while IFS= read -r f; do
    docker run --rm -v helpdesk_storage-data:/data alpine rm -f "/data/$f"
  done < /tmp/_huerfanos.txt
  echo "  $SOBRAN archivos eliminados"
fi
