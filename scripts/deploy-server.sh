#!/usr/bin/env bash
# ==============================================================================
# TecNM Tutorías — Despliegue Unificado en Servidor (PostgreSQL Nativo en Host)
#
# Flujo:
#   1. Valida .env y variables obligatorias (sin imprimir secretos).
#   2. Inicializa/actualiza únicamente la BD propia (tecnm_tutoring) vía
#      docs/database/scripts/init-host-db.sh (sin tocar BDs internas ni pg_hba).
#   3. Construye y levanta backend y frontend con docker compose (puertos de .env).
#   4. Verifica respuesta HTTP 200 en /api/health.
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
ENV_FILE="${ENV_FILE:-$REPO_ROOT/.env}"
SKIP_DB_INIT=0

for arg in "$@"; do
  case "$arg" in
    --skip-db-init) SKIP_DB_INIT=1 ;;
    -h|--help)
      echo "Uso: bash scripts/deploy-server.sh [--skip-db-init]"
      exit 0
      ;;
    *)
      echo "[ERROR] Opción desconocida: $arg" >&2
      exit 2
      ;;
  esac
done

if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] No se encontró $ENV_FILE. Ejecuta: cp .env.example .env y completa las variables." >&2
  exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

for var_name in POSTGRES_DB POSTGRES_USER POSTGRES_PASSWORD JWT_SECRET_KEY; do
  val="${!var_name:-}"
  if [[ -z "$val" ]]; then
    echo "[ERROR] Variable obligatoria faltante en $ENV_FILE: $var_name" >&2
    exit 1
  fi
  if [[ "$val" == *CHANGE_ME* || "$val" == *REPLACE_ME* ]]; then
    echo "[ERROR] $var_name aún contiene un placeholder (CHANGE_ME/REPLACE_ME) en $ENV_FILE." >&2
    exit 1
  fi
done

if (( ${#JWT_SECRET_KEY} < 32 )); then
  echo "[ERROR] JWT_SECRET_KEY debe tener al menos 32 bytes UTF-8." >&2
  exit 1
fi

if docker compose version >/dev/null 2>&1; then
  COMPOSE_CMD=(docker compose)
elif command -v docker-compose >/dev/null 2>&1; then
  COMPOSE_CMD=(docker-compose)
else
  echo "[ERROR] No se encontró 'docker compose' ni 'docker-compose'." >&2
  exit 1
fi

if [[ "$SKIP_DB_INIT" -eq 0 ]]; then
  echo "[1/3] Inicializando esquema propio en PostgreSQL del host..."
  bash "$REPO_ROOT/docs/database/scripts/init-host-db.sh" --env-file "$ENV_FILE" --apply-migrations
else
  echo "[1/3] Inicialización de BD omitida (--skip-db-init)."
fi

echo "[2/3] Construyendo y levantando backend y frontend (docker-compose.yml)..."
cd "$REPO_ROOT"
"${COMPOSE_CMD[@]}" -f "$REPO_ROOT/docker-compose.yml" --env-file "$ENV_FILE" up -d --build

FRONTEND_PORT_VAL="${FRONTEND_PORT:-6100}"
HEALTH_URL="http://127.0.0.1:${FRONTEND_PORT_VAL}/api/health"

echo "[3/3] Verificando salud del stack en $HEALTH_URL..."
OK=0
for _ in $(seq 1 15); do
  if curl -fsS "$HEALTH_URL" >/dev/null 2>&1; then
    OK=1
    break
  fi
  sleep 2
done

"${COMPOSE_CMD[@]}" -f "$REPO_ROOT/docker-compose.yml" --env-file "$ENV_FILE" ps

if [[ "$OK" -ne 1 ]]; then
  echo "[ERROR] $HEALTH_URL no respondió HTTP 200 tras 30s. Revisa: ${COMPOSE_CMD[*]} logs --tail=40 backend frontend" >&2
  exit 1
fi

echo "[OK] Despliegue verificado: $HEALTH_URL -> HTTP 200"
