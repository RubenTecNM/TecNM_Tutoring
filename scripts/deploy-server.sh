#!/usr/bin/env bash
# ==============================================================================
# TecNM Tutorías — Instalador y Despliegue Unificado (Debian Servidor / Local)
#
# Flujo:
#   1. Si falta .env (o con --configure), ejecuta scripts/setup-env.sh.
#   2. Valida variables obligatorias (sin imprimir secretos).
#   3. Modo servidor: inicializa/migra tecnm_tutoring en PostgreSQL del host vía
#      docs/database/scripts/init-host-db.sh (sin tocar BDs internas ni pg_hba).
#      Modo --local-db: levanta PostgreSQL 18 + réplica en Docker.
#   4. Construye y levanta contenedores con docker compose.
#   5. Verifica respuesta HTTP 200 en /api/health.
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
ENV_FILE="${ENV_FILE:-$REPO_ROOT/.env}"

SKIP_DB_INIT=0
LOCAL_DB=0
FORCE_CONFIGURE=0
AUTO_ENV=0
VERIFY_TRIGGERS=0
CHECK_DOCKER_NET=0
ACTION="up"

usage() {
  cat <<'EOF'
Uso: bash scripts/deploy-server.sh [opciones]

Opciones:
  --env-file <ruta>     Archivo .env a usar (por defecto: .env en la raíz).
  --configure           Ejecuta el asistente scripts/setup-env.sh antes de desplegar.
  --auto-env            Si falta .env, lo genera automáticamente sin preguntas.
  --local-db            Usa docker-compose.local-db.yml (PostgreSQL 18 + réplica en Docker).
  --skip-db-init        Omite docs/database/scripts/init-host-db.sh (modo servidor).
  --verify-triggers     Pasa --verify-triggers a init-host-db.sh (smoke test con ROLLBACK).
  --check-docker-net    Pasa --check-docker-net a init-host-db.sh.
  --status              Solo consulta estado de contenedores y /api/health.
  --down                Detiene contenedores del stack (conserva volúmenes y datos).
  -h, --help            Muestra esta ayuda.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env-file)
      [[ $# -ge 2 ]] || { echo "[ERROR] --env-file requiere una ruta." >&2; exit 2; }
      ENV_FILE="$2"; shift 2 ;;
    --configure) FORCE_CONFIGURE=1; shift ;;
    --auto-env) AUTO_ENV=1; shift ;;
    --local-db) LOCAL_DB=1; shift ;;
    --skip-db-init) SKIP_DB_INIT=1; shift ;;
    --verify-triggers) VERIFY_TRIGGERS=1; shift ;;
    --check-docker-net) CHECK_DOCKER_NET=1; shift ;;
    --status) ACTION="status"; shift ;;
    --down) ACTION="down"; shift ;;
    -h|--help) usage; exit 0 ;;
    *)
      echo "[ERROR] Opción desconocida: $1" >&2
      usage >&2
      exit 2 ;;
  esac
done

if docker compose version >/dev/null 2>&1; then
  COMPOSE_CMD=(docker compose)
elif command -v docker-compose >/dev/null 2>&1; then
  COMPOSE_CMD=(docker-compose)
else
  echo "[ERROR] No se encontró 'docker compose' ni 'docker-compose'." >&2
  exit 1
fi

COMPOSE_FILES=(-f "$REPO_ROOT/docker-compose.yml")
if [[ "$LOCAL_DB" -eq 1 ]]; then
  COMPOSE_FILES+=(-f "$REPO_ROOT/docker-compose.local-db.yml")
fi

# Crear o reconfigurar .env automáticamente si se solicitó o falta
if [[ "$ACTION" == "up" && ( ! -f "$ENV_FILE" || "$FORCE_CONFIGURE" -eq 1 ) ]]; then
  SETUP_ARGS=(--env-file "$ENV_FILE" --mode "$([[ "$LOCAL_DB" -eq 1 ]] && echo "local" || echo "server")")
  [[ "$AUTO_ENV" -eq 1 ]] && SETUP_ARGS+=(--auto)
  echo "[0/3] Configurando $ENV_FILE..."
  bash "$SCRIPT_DIR/setup-env.sh" "${SETUP_ARGS[@]}"
fi

if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] No se encontró $ENV_FILE. Ejecuta: bash scripts/setup-env.sh" >&2
  exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

FRONTEND_PORT_VAL="${FRONTEND_PORT:-6100}"
HEALTH_URL="http://127.0.0.1:${FRONTEND_PORT_VAL}/api/health"

if [[ "$ACTION" == "down" ]]; then
  echo "[INFO] Deteniendo contenedores..."
  cd "$REPO_ROOT"
  "${COMPOSE_CMD[@]}" "${COMPOSE_FILES[@]}" --env-file "$ENV_FILE" down
  echo "[OK] Contenedores detenidos (volúmenes preservados)."
  exit 0
fi

if [[ "$ACTION" == "status" ]]; then
  cd "$REPO_ROOT"
  "${COMPOSE_CMD[@]}" "${COMPOSE_FILES[@]}" --env-file "$ENV_FILE" ps
  echo
  if curl -fsS "$HEALTH_URL" >/dev/null 2>&1; then
    echo "[OK] Salud verificada: $HEALTH_URL -> HTTP 200"
    exit 0
  else
    echo "[WARN] $HEALTH_URL no respondió HTTP 200." >&2
    exit 1
  fi
fi

# Validación de secretos obligatorios
for var_name in POSTGRES_DB POSTGRES_USER POSTGRES_PASSWORD JWT_SECRET_KEY; do
  val="${!var_name:-}"
  if [[ -z "$val" ]]; then
    echo "[ERROR] Variable obligatoria faltante en $ENV_FILE: $var_name" >&2
    exit 1
  fi
  if [[ "$val" == *CHANGE_ME* || "$val" == *REPLACE_ME* ]]; then
    echo "[ERROR] $var_name aún contiene un placeholder en $ENV_FILE. Ejecuta: bash scripts/deploy-server.sh --configure" >&2
    exit 1
  fi
done

if (( ${#JWT_SECRET_KEY} < 32 )); then
  echo "[ERROR] JWT_SECRET_KEY debe tener al menos 32 bytes UTF-8." >&2
  exit 1
fi

if [[ "$LOCAL_DB" -eq 1 ]]; then
  echo "[1/3] Modo --local-db activo: PostgreSQL 18 + réplica se inicializarán dentro de Docker."
elif [[ "$SKIP_DB_INIT" -eq 0 ]]; then
  echo "[1/3] Inicializando/migrando esquema propio en PostgreSQL del host..."
  INIT_ARGS=(--env-file "$ENV_FILE" --apply-migrations)
  [[ "$VERIFY_TRIGGERS" -eq 1 ]] && INIT_ARGS+=(--verify-triggers)
  [[ "$CHECK_DOCKER_NET" -eq 1 ]] && INIT_ARGS+=(--check-docker-net)
  bash "$REPO_ROOT/docs/database/scripts/init-host-db.sh" "${INIT_ARGS[@]}"
else
  echo "[1/3] Inicialización de BD omitida (--skip-db-init)."
fi

echo "[2/3] Construyendo y levantando contenedores..."
cd "$REPO_ROOT"
"${COMPOSE_CMD[@]}" "${COMPOSE_FILES[@]}" --env-file "$ENV_FILE" up -d --build

echo "[3/3] Verificando salud del stack en $HEALTH_URL..."
OK=0
for _ in $(seq 1 20); do
  if curl -fsS "$HEALTH_URL" >/dev/null 2>&1; then
    OK=1
    break
  fi
  sleep 2
done

"${COMPOSE_CMD[@]}" "${COMPOSE_FILES[@]}" --env-file "$ENV_FILE" ps

if [[ "$OK" -ne 1 ]]; then
  echo "[ERROR] $HEALTH_URL no respondió HTTP 200 tras 40s. Revisa: ${COMPOSE_CMD[*]} logs --tail=40 backend frontend" >&2
  exit 1
fi

echo "[OK] Despliegue verificado: $HEALTH_URL -> HTTP 200"
