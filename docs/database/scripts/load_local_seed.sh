#!/usr/bin/env bash
# Carga explícita de datos semilla de verificación LOCAL (NO usar en producción).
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

echo "[load_local_seed] Aplicando semilla en '$MAIN_DB'..."
docker exec -i "$DB_CONTAINER" psql -v ON_ERROR_STOP=1 -U "$PG_USER" -d "$MAIN_DB" < "$REPO_ROOT/docs/database/seeds/seed_local_main.sql"

echo "[load_local_seed] Aplicando semilla en '$TUTORING_DB'..."
docker exec -i "$DB_CONTAINER" psql -v ON_ERROR_STOP=1 -U "$PG_USER" -d "$TUTORING_DB" < "$REPO_ROOT/docs/database/seeds/seed_local_tutoring.sql"

echo "[load_local_seed] Semilla local cargada correctamente."
