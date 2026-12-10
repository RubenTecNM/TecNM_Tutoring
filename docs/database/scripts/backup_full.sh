#!/usr/bin/env bash
# ==============================================================================
# TecNM Tutorías — Respaldo Lógico Completo (pg_dump -Fc -Z 6)
#
# - Por defecto (servidor Debian): usa pg_dump/pg_restore nativos del host
#   (/usr/lib/postgresql/{19,18,17,16}/bin o PATH) contra tecnm_tutoring.
# - Con --include-main: respalda también tecnm_main (solo lectura).
# - Con --docker: usa docker exec sobre DB_CONTAINER (desarrollo local).
# - Verifica integridad con pg_restore --list y rota respaldos antiguos.
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"
ENV_FILE="${ENV_FILE:-$REPO_ROOT/.env}"

USE_DOCKER=0
INCLUDE_MAIN=0

usage() {
  cat <<'EOF'
Uso: bash docs/database/scripts/backup_full.sh [opciones]

Opciones:
  --env-file <ruta>   Archivo .env a cargar (por defecto: .env en la raíz).
  --include-main      Respalda también la BD escolar tecnm_main (solo lectura).
  --docker            Ejecuta pg_dump/pg_restore dentro del contenedor DB_CONTAINER.
  -h, --help          Muestra esta ayuda.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env-file)
      [[ $# -ge 2 ]] || { echo "[ERROR] --env-file requiere una ruta." >&2; exit 2; }
      ENV_FILE="$2"; shift 2 ;;
    --include-main) INCLUDE_MAIN=1; shift ;;
    --docker) USE_DOCKER=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *)
      echo "[ERROR] Opción desconocida: $1" >&2
      usage >&2
      exit 2 ;;
  esac
done

if [[ -f "$ENV_FILE" ]]; then
  set -a
  # shellcheck disable=SC1090
  source "$ENV_FILE"
  set +a
fi

DB_CONTAINER="${DB_CONTAINER:-tecnm-db}"
PG_USER="${POSTGRES_USER:-tecnm_app}"
PG_PORT="${POSTGRES_PORT:-5432}"
TUTORING_DB="${POSTGRES_DB:-tecnm_tutoring}"
MAIN_DB_NAME="${MAIN_DB:-tecnm_main}"
BACKUP_DIR="${BACKUP_DIR:-$REPO_ROOT/backups/full}"
RETENTION_DAYS="${RETENTION_DAYS:-7}"
TIMESTAMP="$(date +%Y%m%d_%H%M%S)"

DOCKER_PG_HOST="${POSTGRES_HOST:-host.docker.internal}"
if [[ -n "${POSTGRES_HOST_CLI:-}" ]]; then
  PG_HOST="$POSTGRES_HOST_CLI"
elif [[ "$DOCKER_PG_HOST" == "host.docker.internal" ]]; then
  PG_HOST="127.0.0.1"
else
  PG_HOST="$DOCKER_PG_HOST"
fi

PG_SSL_MODE="$(echo "${POSTGRES_SSL_MODE:-prefer}" | tr '[:upper:]' '[:lower:]')"
[[ "$PG_SSL_MODE" == "verifyfull" ]] && PG_SSL_MODE="verify-full"

find_pg_bin() {
  local tool="$1"
  for ver in 19 18 17 16 15; do
    if [[ -x "/usr/lib/postgresql/$ver/bin/$tool" ]]; then
      printf '%s' "/usr/lib/postgresql/$ver/bin/$tool"
      return 0
    fi
  done
  command -v "$tool" || true
}

DBS=("$TUTORING_DB")
[[ "$INCLUDE_MAIN" -eq 1 ]] && DBS+=("$MAIN_DB_NAME")

mkdir -p "$BACKUP_DIR"

if [[ "$USE_DOCKER" -eq 0 ]]; then
  PG_DUMP_BIN="$(find_pg_bin pg_dump)"
  PG_RESTORE_BIN="$(find_pg_bin pg_restore)"
  if [[ -z "$PG_DUMP_BIN" || -z "$PG_RESTORE_BIN" ]]; then
    echo "[ERROR] No se encontraron 'pg_dump' y 'pg_restore' en el servidor Debian." >&2
    echo "        Instala postgresql-client-<versión> (ej. sudo apt install -y postgresql-client-19)." >&2
    exit 1
  fi
  : "${POSTGRES_PASSWORD:?Defina POSTGRES_PASSWORD en $ENV_FILE}"
  export PGPASSWORD="$POSTGRES_PASSWORD"
  export PGSSLMODE="$PG_SSL_MODE"
  trap 'unset PGPASSWORD' EXIT

  echo "[backup_full] Modo nativo Debian ($PG_HOST:$PG_PORT) usando $PG_DUMP_BIN"
  for DB_NAME in "${DBS[@]}"; do
    OUT_FILE="$BACKUP_DIR/${DB_NAME}_${TIMESTAMP}.dump"
    echo "[backup_full] Respaldando '$DB_NAME' -> $OUT_FILE"
    "$PG_DUMP_BIN" -h "$PG_HOST" -p "$PG_PORT" -U "$PG_USER" -d "$DB_NAME" -Fc -Z 6 -f "$OUT_FILE"

    if [[ ! -s "$OUT_FILE" ]]; then
      echo "[backup_full] ERROR: archivo vacío $OUT_FILE" >&2
      exit 1
    fi
    chmod 600 "$OUT_FILE"

    ENTRY_COUNT="$("$PG_RESTORE_BIN" --list "$OUT_FILE" | grep -cvE '^(;|$)')"
    echo "[backup_full] Integridad OK ($DB_NAME): $ENTRY_COUNT objetos verificados con pg_restore --list"
  done
else
  echo "[backup_full] Modo Docker local (contenedor: $DB_CONTAINER)"
  for DB_NAME in "${DBS[@]}"; do
    OUT_FILE="$BACKUP_DIR/${DB_NAME}_${TIMESTAMP}.dump"
    echo "[backup_full] Respaldando '$DB_NAME' -> $OUT_FILE"
    docker exec "$DB_CONTAINER" pg_dump -U "$PG_USER" -d "$DB_NAME" -Fc -Z 6 > "$OUT_FILE"

    if [[ ! -s "$OUT_FILE" ]]; then
      echo "[backup_full] ERROR: archivo vacío $OUT_FILE" >&2
      exit 1
    fi
    chmod 600 "$OUT_FILE"

    ENTRY_COUNT="$(docker exec -i "$DB_CONTAINER" pg_restore --list < "$OUT_FILE" | grep -cvE '^(;|$)')"
    echo "[backup_full] Integridad OK ($DB_NAME): $ENTRY_COUNT objetos verificados con pg_restore --list"
  done
fi

echo "[backup_full] Rotando respaldos con antigüedad > ${RETENTION_DAYS} días en $BACKUP_DIR"
find "$BACKUP_DIR" -type f -name '*.dump' -mtime +"$RETENTION_DAYS" -delete
echo "[backup_full] Completado."
