#!/usr/bin/env bash
# ==============================================================================
# TecNM Tutorías — Inicialización Segura de PostgreSQL en Host (solo tecnm_tutoring)
#
# - Escenario A (mínimo privilegio): conecta directo a POSTGRES_DB pre-creada.
# - Escenario B (CREATEDB): crea únicamente POSTGRES_DB (UTF-8) si aún no existe.
# - NUNCA modifica postgresql.conf, pg_hba.conf, firewall ni BDs internas del colegio.
# - Guardia anti-destrucción: solo aplica 02_tutoring.sql si la BD está vacía.
# ==============================================================================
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

: "${POSTGRES_DB:?Defina POSTGRES_DB en $ENV_FILE}"
: "${POSTGRES_USER:?Defina POSTGRES_USER en $ENV_FILE}"
: "${POSTGRES_PASSWORD:?Defina POSTGRES_PASSWORD en $ENV_FILE}"

if [[ "$POSTGRES_PASSWORD" == *CHANGE_ME* || "$POSTGRES_PASSWORD" == *REPLACE_ME* ]]; then
  echo "[ERROR] POSTGRES_PASSWORD contiene un placeholder (CHANGE_ME/REPLACE_ME)." >&2
  exit 1
fi

if ! command -v psql >/dev/null 2>&1; then
  echo "[ERROR] No se encontró el cliente 'psql' en el servidor. Instala postgresql-client." >&2
  exit 1
fi

DOCKER_PG_HOST="${POSTGRES_HOST:-host.docker.internal}"
if [[ -n "${POSTGRES_HOST_CLI:-}" ]]; then
  PG_HOST="$POSTGRES_HOST_CLI"
elif [[ "$DOCKER_PG_HOST" == "host.docker.internal" ]]; then
  PG_HOST="127.0.0.1"
else
  PG_HOST="$DOCKER_PG_HOST"
fi

PG_PORT="${POSTGRES_PORT:-5432}"
PG_MAINT_DB="${POSTGRES_MAINTENANCE_DB:-postgres}"
PG_SSL_MODE="$(echo "${POSTGRES_SSL_MODE:-prefer}" | tr '[:upper:]' '[:lower:]')"
[[ "$PG_SSL_MODE" == "verifyfull" ]] && PG_SSL_MODE="verify-full"

export PGPASSWORD="$POSTGRES_PASSWORD"
export PGSSLMODE="$PG_SSL_MODE"
trap 'unset PGPASSWORD' EXIT

echo "[1/4] Verificando conectividad con '$POSTGRES_DB' en $PG_HOST:$PG_PORT..."
if ! psql -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "SELECT 1;" >/dev/null 2>&1; then
  CAN_CREATE="$(psql -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$PG_MAINT_DB" -tAc "SELECT rolcreatedb FROM pg_roles WHERE rolname = current_user;" | tr -d '[:space:]')"
  if [[ "$CAN_CREATE" == "t" ]]; then
    echo "  [INFO] Creando base de datos propia '$POSTGRES_DB' (UTF-8)..."
    psql -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$PG_MAINT_DB" \
      -v dbname="$POSTGRES_DB" <<< "CREATE DATABASE :\"dbname\" ENCODING 'UTF8';"
  else
    echo "[ERROR] La base '$POSTGRES_DB' no existe y '$POSTGRES_USER' no tiene CREATEDB. Solicite al DBA crearla." >&2
    exit 1
  fi
fi

echo "[2/4] Verificando permisos USAGE y CREATE en SCHEMA public..."
HAS_PERM="$(psql -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc \
  "SELECT has_schema_privilege(current_user, 'public', 'USAGE') AND has_schema_privilege(current_user, 'public', 'CREATE');" | tr -d '[:space:]')"
if [[ "$HAS_PERM" != "t" ]]; then
  echo "[ERROR] '$POSTGRES_USER' carece de USAGE/CREATE en SCHEMA public de '$POSTGRES_DB'." >&2
  exit 1
fi

echo "[3/4] Evaluando estado del esquema (guardia anti-destrucción)..."
CORE_COUNT="$(psql -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc \
  "SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_name='tutoring_deliverables';" | tr -d '[:space:]')"

if [[ "$CORE_COUNT" == "0" ]]; then
  echo "  [INFO] Base vacía detectada. Aplicando estructura de users (sin usuarios demo) y 02_tutoring.sql..."
  psql -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
    -f "$REPO_ROOT/docs/database/22_external_identity_users.sql"
  psql -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
    -f "$REPO_ROOT/docs/database/02_tutoring.sql"
else
  echo "  [OK] Base ya inicializada. Aplicando migraciones idempotentes 21 y 22..."
  psql -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
    -f "$REPO_ROOT/docs/database/22_external_identity_users.sql"
  psql -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
    -f "$REPO_ROOT/docs/database/21_audit_log_triggers.sql"
fi

echo "[4/4] Verificando tablas creadas en '$POSTGRES_DB'..."
psql -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "\dt"
echo "[OK] Inicialización de '$POSTGRES_DB' completada (sin modificar BDs internas del colegio)."
