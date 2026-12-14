#!/usr/bin/env bash
# ==============================================================================
# TecNM Tutorías — Respaldo Físico Base/Incremental (pg_basebackup + WAL)
#
# - Por defecto (servidor Debian): usa psql/pg_basebackup nativos del host
#   (/usr/lib/postgresql/{19,18,17,16,15}/bin o PATH) contra PostgreSQL local.
# - Con --docker: usa docker exec sobre DB_CONTAINER (desarrollo local).
# - Con --base: fuerza un respaldo físico base completo (ignora manifest previo).
# - Si summarize_wal=on y existe manifest previo, usa respaldo incremental
#   nativo de PostgreSQL 17+ / 19 (--incremental).
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"
ENV_FILE="${ENV_FILE:-$REPO_ROOT/.env}"

USE_DOCKER=0
FORCE_BASE=0

usage() {
  cat <<'EOF'
Uso: bash docs/database/scripts/backup_incremental.sh [opciones]

Opciones:
  --env-file <ruta>   Archivo .env a cargar (por defecto: .env en la raíz).
  --base              Fuerza un respaldo físico base completo.
  --docker            Ejecuta psql/pg_basebackup dentro del contenedor DB_CONTAINER.
  -h, --help          Muestra esta ayuda.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env-file)
      [[ $# -ge 2 ]] || { echo "[ERROR] --env-file requiere una ruta." >&2; exit 2; }
      ENV_FILE="$2"; shift 2 ;;
    --base) FORCE_BASE=1; shift ;;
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
PG_USER="${PG_REPLICATION_USER:-${POSTGRES_USER:-tecnm_app}}"
PG_PASS="${PG_REPLICATION_PASSWORD:-${POSTGRES_PASSWORD:-}}"
PG_PORT="${POSTGRES_PORT:-5432}"
PG_MAINT_DB="${POSTGRES_MAINTENANCE_DB:-postgres}"
BACKUP_DIR="${BACKUP_DIR:-$REPO_ROOT/backups/incremental}"
RETENTION_DAYS="${RETENTION_DAYS:-14}"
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

mkdir -p "$BACKUP_DIR"
LAST_MANIFEST="$(find "$BACKUP_DIR" -maxdepth 2 -name 'backup_manifest' | sort | tail -n 1 || true)"
TARGET_DIR="$BACKUP_DIR/pg_${TIMESTAMP}"
mkdir -p "$TARGET_DIR"
chmod 700 "$TARGET_DIR"

if [[ "$USE_DOCKER" -eq 0 ]]; then
  PSQL_BIN="$(find_pg_bin psql)"
  PG_BASEBACKUP_BIN="$(find_pg_bin pg_basebackup)"
  if [[ -z "$PSQL_BIN" || -z "$PG_BASEBACKUP_BIN" ]]; then
    echo "[ERROR] No se encontraron 'psql' y 'pg_basebackup' en el servidor Debian." >&2
    echo "        Instala postgresql-client-<versión> (ej. sudo apt install -y postgresql-client-19)." >&2
    exit 1
  fi
  : "${PG_PASS:?Defina POSTGRES_PASSWORD (o PG_REPLICATION_PASSWORD) en $ENV_FILE}"
  export PGPASSWORD="$PG_PASS"
  export PGSSLMODE="$PG_SSL_MODE"
  trap 'unset PGPASSWORD' EXIT

  echo "[backup_incremental] Modo nativo Debian ($PG_HOST:$PG_PORT) usando $PG_BASEBACKUP_BIN"
  SUMMARIZE_WAL="$("$PSQL_BIN" -h "$PG_HOST" -p "$PG_PORT" -U "$PG_USER" -d "$PG_MAINT_DB" -tAc "SHOW summarize_wal;" 2>/dev/null || echo "off")"

  if [[ "$FORCE_BASE" -eq 0 && "$SUMMARIZE_WAL" == "on" && -n "$LAST_MANIFEST" ]]; then
    echo "[backup_incremental] Modo: INCREMENTAL NATIVO PG 19 (base: $LAST_MANIFEST)"
    "$PG_BASEBACKUP_BIN" -h "$PG_HOST" -p "$PG_PORT" -U "$PG_USER" -D "$TARGET_DIR" \
      -Ft -z -X stream --manifest-checksums=SHA256 \
      --incremental="$LAST_MANIFEST"
  else
    echo "[backup_incremental] Modo: BASE FÍSICO + WAL (-X stream, summarize_wal=$SUMMARIZE_WAL)"
    if [[ "$SUMMARIZE_WAL" != "on" ]]; then
      echo "[backup_incremental] Nota: para incrementales por bloque en PG 19 habilita summarize_wal=on y wal_level=replica."
    fi
    "$PG_BASEBACKUP_BIN" -h "$PG_HOST" -p "$PG_PORT" -U "$PG_USER" -D "$TARGET_DIR" \
      -Ft -z -X stream --manifest-checksums=SHA256
  fi
else
  echo "[backup_incremental] Modo Docker local (contenedor: $DB_CONTAINER)"
  SUMMARIZE_WAL="$(docker exec "$DB_CONTAINER" psql -U "$PG_USER" -d "$PG_MAINT_DB" -tAc "SHOW summarize_wal;")"
  CONTAINER_TMP="/tmp/pg_inc_${TIMESTAMP}"

  cleanup() {
    docker exec "$DB_CONTAINER" rm -rf "$CONTAINER_TMP" >/dev/null 2>&1 || true
  }
  trap cleanup EXIT

  if [[ "$FORCE_BASE" -eq 0 && "$SUMMARIZE_WAL" == "on" && -n "$LAST_MANIFEST" ]]; then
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
fi

if [[ ! -f "$TARGET_DIR/backup_manifest" ]]; then
  echo "[backup_incremental] ERROR: no se generó backup_manifest en $TARGET_DIR" >&2
  exit 1
fi

echo "[backup_incremental] Respaldo verificado en $TARGET_DIR (manifest SHA256 presente)."
find "$BACKUP_DIR" -maxdepth 1 -type d -name 'pg_*' -mtime +"$RETENTION_DAYS" -exec rm -rf {} +
