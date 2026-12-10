#!/usr/bin/env bash
# Respaldo físico base/incremental (pg_basebackup + WAL) para PostgreSQL 19 en tecnm-db.
# Si summarize_wal=on y existe manifest previo, usa respaldo incremental nativo PG 19 (--incremental).
# En otro caso realiza respaldo físico base con WAL embebido (-X stream) + manifest SHA256.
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
BACKUP_DIR="${BACKUP_DIR:-$REPO_ROOT/backups/incremental}"
RETENTION_DAYS="${RETENTION_DAYS:-14}"
TIMESTAMP="$(date +%Y%m%d_%H%M%S)"
FORCE_BASE="${1:-}"

mkdir -p "$BACKUP_DIR"

SUMMARIZE_WAL="$(docker exec "$DB_CONTAINER" psql -U "$PG_USER" -d postgres -tAc "SHOW summarize_wal;")"
LAST_MANIFEST="$(find "$BACKUP_DIR" -maxdepth 2 -name 'backup_manifest' | sort | tail -n 1 || true)"

CONTAINER_TMP="/tmp/pg_inc_${TIMESTAMP}"
TARGET_DIR="$BACKUP_DIR/pg_${TIMESTAMP}"
mkdir -p "$TARGET_DIR"

cleanup() {
  docker exec "$DB_CONTAINER" rm -rf "$CONTAINER_TMP" >/dev/null 2>&1 || true
}
trap cleanup EXIT

if [[ "$FORCE_BASE" != "--base" && "$SUMMARIZE_WAL" == "on" && -n "$LAST_MANIFEST" ]]; then
  echo "[backup_incremental] Modo: INCREMENTAL NATIVO PG 19 (base: $LAST_MANIFEST)"
  docker cp "$LAST_MANIFEST" "$DB_CONTAINER:/tmp/prev_manifest_${TIMESTAMP}"
  docker exec "$DB_CONTAINER" pg_basebackup -U "$PG_USER" -D "$CONTAINER_TMP" \
    -Ft -z -X stream --manifest-checksums=SHA256 \
    --incremental="/tmp/prev_manifest_${TIMESTAMP}"
  docker exec "$DB_CONTAINER" rm -f "/tmp/prev_manifest_${TIMESTAMP}" || true
else
  echo "[backup_incremental] Modo: BASE FÍSICO + WAL (-X stream, summarize_wal=$SUMMARIZE_WAL)"
  if [[ "$SUMMARIZE_WAL" != "on" ]]; then
    echo "[backup_incremental] Nota: para incrementales por bloque en PG 19 habilita summarize_wal=on y wal_level=replica."
  fi
  docker exec "$DB_CONTAINER" pg_basebackup -U "$PG_USER" -D "$CONTAINER_TMP" \
    -Ft -z -X stream --manifest-checksums=SHA256
fi

docker cp "$DB_CONTAINER:$CONTAINER_TMP/." "$TARGET_DIR/"

if [[ ! -f "$TARGET_DIR/backup_manifest" ]]; then
  echo "[backup_incremental] ERROR: no se generó backup_manifest en $TARGET_DIR" >&2
  exit 1
fi

echo "[backup_incremental] Respaldo verificado en $TARGET_DIR (manifest SHA256 presente)."
find "$BACKUP_DIR" -maxdepth 1 -type d -name 'pg_*' -mtime +"$RETENTION_DAYS" -exec rm -rf {} +
