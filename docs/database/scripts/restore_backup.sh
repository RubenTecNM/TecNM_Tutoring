#!/usr/bin/env bash
# Restauración controlada de respaldo lógico (.dump) con validación previa y confirmación explícita.
# Uso: ./restore_backup.sh <ruta_archivo.dump> [nombre_bd_destino] [--confirm]
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "Uso: $0 <archivo.dump> [bd_destino] [--confirm]" >&2
  exit 1
fi

DUMP_FILE="$1"
TARGET_DB="${2:-tecnm_tutoring_restore_test}"
CONFIRM_FLAG="${3:-}"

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

if [[ ! -f "$DUMP_FILE" || ! -s "$DUMP_FILE" ]]; then
  echo "[restore_backup] ERROR: archivo inválido o inexistente: $DUMP_FILE" >&2
  exit 1
fi

echo "[restore_backup] Validando integridad de $DUMP_FILE..."
ENTRY_COUNT="$(docker exec -i "$DB_CONTAINER" pg_restore --list < "$DUMP_FILE" | grep -cvE '^(;|$)')"
echo "[restore_backup] Validación OK: $ENTRY_COUNT objetos detectados."

if [[ "$CONFIRM_FLAG" != "--confirm" ]]; then
  read -r -p "¿Restaurar '$DUMP_FILE' en la base '$TARGET_DB' (puede sobrescribir datos)? Escribe SI para continuar: " ANSWER
  if [[ "$ANSWER" != "SI" ]]; then
    echo "[restore_backup] Operación cancelada."
    exit 0
  fi
fi

DB_EXISTS="$(docker exec "$DB_CONTAINER" psql -U "$PG_USER" -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$TARGET_DB';")"
if [[ "$DB_EXISTS" != "1" ]]; then
  echo "[restore_backup] Creando base destino '$TARGET_DB'..."
  docker exec "$DB_CONTAINER" psql -U "$PG_USER" -d postgres -c "CREATE DATABASE \"$TARGET_DB\";"
fi

echo "[restore_backup] Restaurando en '$TARGET_DB'..."
docker exec -i "$DB_CONTAINER" pg_restore -U "$PG_USER" -d "$TARGET_DB" \
  --clean --if-exists --no-owner --no-privileges < "$DUMP_FILE"

echo "[restore_backup] Restauración completada en '$TARGET_DB'."
