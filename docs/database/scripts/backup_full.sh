#!/usr/bin/env bash
# Respaldo lógico completo (pg_dump -Fc) de tecnm_tutoring y tecnm_main con verificación y rotación.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"
ENV_FILE="${ENV_FILE:-$REPO_ROOT/.env}"

if [[ -f "$ENV_FILE" ]]; then
  set -a
  # shellcheck disable=SC1090
  source "$ENV_FILE"
  set +a
fi

DB_CONTAINER="${DB_CONTAINER:-tecnm-db}"
PG_USER="${POSTGRES_USER:-tecnm_app}"
TUTORING_DB="${POSTGRES_DB:-tecnm_tutoring}"
MAIN_DB="${MAIN_DB:-tecnm_main}"
BACKUP_DIR="${BACKUP_DIR:-$REPO_ROOT/backups/full}"
RETENTION_DAYS="${RETENTION_DAYS:-7}"
TIMESTAMP="$(date +%Y%m%d_%H%M%S)"

mkdir -p "$BACKUP_DIR"

for DB_NAME in "$TUTORING_DB" "$MAIN_DB"; do
  OUT_FILE="$BACKUP_DIR/${DB_NAME}_${TIMESTAMP}.dump"
  echo "[backup_full] Respaldando '$DB_NAME' -> $OUT_FILE"
  docker exec "$DB_CONTAINER" pg_dump -U "$PG_USER" -d "$DB_NAME" -Fc -Z 6 > "$OUT_FILE"

  if [[ ! -s "$OUT_FILE" ]]; then
    echo "[backup_full] ERROR: archivo vacío $OUT_FILE" >&2
    exit 1
  fi

  ENTRY_COUNT="$(docker exec -i "$DB_CONTAINER" pg_restore --list < "$OUT_FILE" | grep -cvE '^(;|$)')"
  echo "[backup_full] Integridad OK ($DB_NAME): $ENTRY_COUNT objetos verificados con pg_restore --list"
done

echo "[backup_full] Rotando respaldos con antigüedad > ${RETENTION_DAYS} días en $BACKUP_DIR"
find "$BACKUP_DIR" -type f -name '*.dump' -mtime +"$RETENTION_DAYS" -delete
echo "[backup_full] Completado."
