#!/usr/bin/env bash
# ==============================================================================
# TecNM Tutorías — Asistente Rápido para Crear / Actualizar .env
#
# - Genera secretos seguros (JWT_SECRET_KEY y contraseñas) automáticamente.
# - Soporta modo servidor Debian (PostgreSQL nativo) y modo local Docker.
# - Autocompleta URLs de TecNM_LoginControl a partir de la URL base del portal.
# - Aplica permisos 600 al .env y nunca imprime secretos en pantalla.
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

ENV_FILE="$REPO_ROOT/.env"
MODE="server"
AUTO_MODE=0

usage() {
  cat <<'EOF'
Uso: bash scripts/setup-env.sh [opciones]

Opciones:
  --env-file <ruta>     Ruta del archivo .env (por defecto: .env en la raíz).
  --mode <server|local> Modo de despliegue: 'server' (PostgreSQL nativo Debian)
                        o 'local' (PostgreSQL + réplica en Docker).
  --auto                No interactivo: genera .env usando valores actuales o
                        defaults seguros (ideal para entorno local rápido).
  -h, --help            Muestra esta ayuda.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env-file)
      [[ $# -ge 2 ]] || { echo "[ERROR] --env-file requiere una ruta." >&2; exit 2; }
      ENV_FILE="$2"; shift 2 ;;
    --mode)
      [[ $# -ge 2 ]] || { echo "[ERROR] --mode requiere 'server' o 'local'." >&2; exit 2; }
      MODE="$2"; shift 2 ;;
    --auto)
      AUTO_MODE=1; shift ;;
    -h|--help)
      usage; exit 0 ;;
    *)
      echo "[ERROR] Opción desconocida: $1" >&2
      usage >&2
      exit 2 ;;
  esac
done

if [[ "$MODE" != "server" && "$MODE" != "local" ]]; then
  echo "[ERROR] --mode debe ser 'server' o 'local'." >&2
  exit 2
fi

gen_secret_b64() {
  if command -v openssl >/dev/null 2>&1; then
    openssl rand -base64 48 | tr -d '\n'
  else
    python3 -c "import secrets, base64; print(base64.b64encode(secrets.token_bytes(48)).decode())"
  fi
}

gen_password_hex() {
  if command -v openssl >/dev/null 2>&1; then
    openssl rand -hex 16
  else
    python3 -c "import secrets; print(secrets.token_hex(16))"
  fi
}

is_placeholder() {
  local v="${1:-}"
  [[ -z "$v" || "$v" == *CHANGE_ME* || "$v" == *REPLACE_ME* ]]
}

# Cargar valores previos si ya existe .env
if [[ -f "$ENV_FILE" ]]; then
  set -a
  # shellcheck disable=SC1090
  source "$ENV_FILE"
  set +a
fi

prompt_val() {
  local label="$1"
  local current="$2"
  local reply=""
  if [[ "$AUTO_MODE" -eq 1 ]]; then
    printf '%s' "$current"
    return
  fi
  read -r -p "$label [$current]: " reply
  printf '%s' "${reply:-$current}"
}

prompt_secret() {
  local label="$1"
  local current="$2"
  local auto_gen="$3"
  local reply=""

  if [[ "$AUTO_MODE" -eq 1 ]]; then
    if is_placeholder "$current"; then
      printf '%s' "$auto_gen"
    else
      printf '%s' "$current"
    fi
    return
  fi

  local hint="Enter para autogenerar"
  if ! is_placeholder "$current"; then
    hint="Enter para conservar actual"
  fi
  read -r -s -p "$label ($hint): " reply
  echo >&2
  if [[ -n "$reply" ]]; then
    printf '%s' "$reply"
  elif ! is_placeholder "$current"; then
    printf '%s' "$current"
  else
    printf '%s' "$auto_gen"
  fi
}

if [[ "$AUTO_MODE" -eq 0 ]]; then
  echo "=================================================================="
  echo " TecNM Tutorías — Configuración Rápida de .env (modo: $MODE)"
  echo "=================================================================="
  echo "Presiona Enter para aceptar los valores entre corchetes."
  echo
fi

# 1. PostgreSQL principal de Tutorías
PG_HOST_DEF="${POSTGRES_HOST:-host.docker.internal}"
PG_HOST_CLI_DEF="${POSTGRES_HOST_CLI:-127.0.0.1}"
PG_PORT_DEF="${POSTGRES_PORT:-5432}"
PG_DB_DEF="${POSTGRES_DB:-tecnm_tutoring}"
PG_USER_DEF="${POSTGRES_USER:-tecnm_app}"
PG_SSL_DEF="${POSTGRES_SSL_MODE:-$([[ "$MODE" == "local" ]] && echo "Disable" || echo "Prefer")}"
PG_MAINT_DEF="${POSTGRES_MAINTENANCE_DB:-postgres}"

POSTGRES_HOST_VAL="$(prompt_val "Host PostgreSQL (para Docker)" "$PG_HOST_DEF")"
POSTGRES_HOST_CLI_VAL="$(prompt_val "Host PostgreSQL (para CLI host)" "$PG_HOST_CLI_DEF")"
POSTGRES_PORT_VAL="$(prompt_val "Puerto PostgreSQL" "$PG_PORT_DEF")"
POSTGRES_DB_VAL="$(prompt_val "Base de datos Tutorías" "$PG_DB_DEF")"
POSTGRES_USER_VAL="$(prompt_val "Usuario PostgreSQL" "$PG_USER_DEF")"
POSTGRES_PASSWORD_VAL="$(prompt_secret "Contraseña PostgreSQL ($POSTGRES_USER_VAL)" "${POSTGRES_PASSWORD:-}" "$(gen_password_hex)")"
POSTGRES_SSL_MODE_VAL="$(prompt_val "Modo SSL PostgreSQL (Disable|Prefer|Require)" "$PG_SSL_DEF")"

# 2. BD institucional de lectura (tecnm_main — opcional; si no existe, queda en blanco y usa modo autónomo)
MAIN_DB_HOST_VAL=""
MAIN_DB_PORT_VAL=""
MAIN_DB_VAL=""
MAIN_DB_USER_VAL=""
MAIN_DB_PASSWORD_VAL=""
MAIN_DB_SSL_MODE_VAL=""

if [[ "$MODE" == "local" ]]; then
  MAIN_DB_VAL="${MAIN_DB:-tecnm_main}"
elif [[ "$AUTO_MODE" -eq 0 ]]; then
  echo
  read -r -p "¿El servidor tiene una BD escolar separada (tecnm_main)? [s/N]: " has_main_db
  if [[ "${has_main_db,,}" == "s" || "${has_main_db,,}" == "si" || "${has_main_db,,}" == "sí" ]]; then
    MAIN_HOST_DEF="${MAIN_DB_HOST:-$POSTGRES_HOST_VAL}"
    MAIN_PORT_DEF="${MAIN_DB_PORT:-$POSTGRES_PORT_VAL}"
    MAIN_DB_DEF="${MAIN_DB:-tecnm_main}"
    MAIN_USER_DEF="${MAIN_DB_USER:-$POSTGRES_USER_VAL}"
    MAIN_SSL_DEF="${MAIN_DB_SSL_MODE:-$POSTGRES_SSL_MODE_VAL}"
    MAIN_PASS_CURRENT="${MAIN_DB_PASSWORD:-}"
    if is_placeholder "$MAIN_PASS_CURRENT"; then
      MAIN_PASS_CURRENT="$POSTGRES_PASSWORD_VAL"
    fi
    MAIN_DB_HOST_VAL="$(prompt_val "Host BD Escolar" "$MAIN_HOST_DEF")"
    MAIN_DB_PORT_VAL="$(prompt_val "Puerto BD Escolar" "$MAIN_PORT_DEF")"
    MAIN_DB_VAL="$(prompt_val "Nombre BD Escolar" "$MAIN_DB_DEF")"
    MAIN_DB_USER_VAL="$(prompt_val "Usuario BD Escolar (solo lectura)" "$MAIN_USER_DEF")"
    MAIN_DB_PASSWORD_VAL="$(prompt_secret "Contraseña BD Escolar" "$MAIN_PASS_CURRENT" "$POSTGRES_PASSWORD_VAL")"
    MAIN_DB_SSL_MODE_VAL="$MAIN_SSL_DEF"
  else
    echo "  [OK] Modo autónomo activado: los catálogos (periodos y carreras) vivirán en $POSTGRES_DB."
  fi
fi

# 3. Puertos y JWT
BACKEND_PORT_VAL="$(prompt_val "Puerto Backend (.NET)" "${BACKEND_PORT:-6090}")"
FRONTEND_PORT_VAL="$(prompt_val "Puerto Frontend (Nginx)" "${FRONTEND_PORT:-6100}")"
DB_PORT_VAL="${DB_PORT:-5439}"
DB_REPLICA_PORT_VAL="${DB_REPLICA_PORT:-5440}"

CORS_DEF="${CORS_ALLOWED_ORIGIN:-$([[ "$MODE" == "local" ]] && echo "http://localhost:${FRONTEND_PORT_VAL}" || echo "https://tutorias.tecnm-monclova.local")}"
CORS_ALLOWED_ORIGIN_VAL="$(prompt_val "Origen CORS permitido" "$CORS_DEF")"

JWT_CURRENT="${JWT_SECRET_KEY:-}"
if is_placeholder "$JWT_CURRENT" || (( ${#JWT_CURRENT} < 32 )); then
  JWT_SECRET_KEY_VAL="$(gen_secret_b64)"
  [[ "$AUTO_MODE" -eq 0 ]] && echo "  [OK] JWT_SECRET_KEY autogenerada (64 chars base64)."
else
  JWT_SECRET_KEY_VAL="$JWT_CURRENT"
  [[ "$AUTO_MODE" -eq 0 ]] && echo "  [OK] JWT_SECRET_KEY existente conservada."
fi

# 4. TecNM_LoginControl (opcional, con autocompletado de endpoints)
LC_PORTAL_VAL="${LOGIN_CONTROL_PORTAL_URL:-}"
LC_AUTH_VAL="${LOGIN_CONTROL_AUTHORIZE_URL:-}"
LC_EXCHANGE_VAL="${LOGIN_CONTROL_EXCHANGE_URL:-}"
LC_VALIDATE_VAL="${LOGIN_CONTROL_VALIDATE_SESSION_URL:-}"
LC_MODULE_ID_VAL="${LOGIN_CONTROL_MODULE_ID:-}"
LC_API_KEY_VAL="${LOGIN_CONTROL_API_KEY:-}"
LC_ALLOW_INVALID_VAL="${LOGIN_CONTROL_ALLOW_INVALID_CERT:-false}"
VITE_LC_URL_VAL="${VITE_LOGIN_CONTROL_URL:-$LC_PORTAL_VAL}"

if [[ "$AUTO_MODE" -eq 0 ]]; then
  echo
  read -r -p "¿Configurar TecNM_LoginControl ahora? [s/N]: " cfg_lc
  if [[ "${cfg_lc,,}" == "s" || "${cfg_lc,,}" == "si" || "${cfg_lc,,}" == "sí" ]]; then
    LC_PORTAL_VAL="$(prompt_val "URL pública del portal LoginControl (ej. https://localhost:6010)" "${LC_PORTAL_VAL:-https://localhost:6010}")"
    LC_PORTAL_VAL="${LC_PORTAL_VAL%/}"
    VITE_LC_URL_VAL="$LC_PORTAL_VAL"

    API_BROWSER_DEF="${LC_AUTH_VAL%/api/modules/authorize}"
    [[ -z "$API_BROWSER_DEF" ]] && API_BROWSER_DEF="$LC_PORTAL_VAL"
    API_BROWSER_BASE="$(prompt_val "URL base API LoginControl para navegador (ej. https://localhost:7001 o igual al portal)" "$API_BROWSER_DEF")"
    API_BROWSER_BASE="${API_BROWSER_BASE%/}"

    API_DOCKER_DEF="${LC_EXCHANGE_VAL%/api/modules/exchange}"
    [[ -z "$API_DOCKER_DEF" ]] && API_DOCKER_DEF="${API_BROWSER_BASE/localhost/host.docker.internal}"
    API_DOCKER_BASE="$(prompt_val "URL base API LoginControl desde Docker backend" "$API_DOCKER_DEF")"
    API_DOCKER_BASE="${API_DOCKER_BASE%/}"

    LC_AUTH_VAL="${API_BROWSER_BASE}/api/modules/authorize"
    LC_EXCHANGE_VAL="${API_DOCKER_BASE}/api/modules/exchange"
    LC_VALIDATE_VAL="${API_DOCKER_BASE}/api/modules/validate-session"
    LC_MODULE_ID_VAL="$(prompt_val "LOGIN_CONTROL_MODULE_ID (UUID)" "$LC_MODULE_ID_VAL")"
    LC_API_KEY_VAL="$(prompt_secret "LOGIN_CONTROL_API_KEY (64 hex)" "$LC_API_KEY_VAL" "")"
    LC_ALLOW_INVALID_VAL="$(prompt_val "¿Permitir certificado autofirmado en LoginControl? (true|false)" "$LC_ALLOW_INVALID_VAL")"
  fi
fi

# Respaldo previo si ya existía .env
if [[ -f "$ENV_FILE" ]]; then
  BACKUP_FILE="${ENV_FILE}.bak.$(date +%Y%m%d%H%M%S)"
  cp "$ENV_FILE" "$BACKUP_FILE"
  chmod 600 "$BACKUP_FILE"
fi

cat > "$ENV_FILE" <<EOF
# Generado automáticamente por scripts/setup-env.sh (modo: $MODE)
# NUNCA commitear este archivo en Git.

# ==========================================
# PostgreSQL (BD propia de Tutorías)
# ==========================================
POSTGRES_HOST=$POSTGRES_HOST_VAL
POSTGRES_HOST_CLI=$POSTGRES_HOST_CLI_VAL
POSTGRES_PORT=$POSTGRES_PORT_VAL
POSTGRES_DB=$POSTGRES_DB_VAL
POSTGRES_USER=$POSTGRES_USER_VAL
POSTGRES_PASSWORD=$POSTGRES_PASSWORD_VAL
POSTGRES_SSL_MODE=$POSTGRES_SSL_MODE_VAL
POSTGRES_MAINTENANCE_DB=$PG_MAINT_DEF

# ==========================================
# BD Institucional de Lectura (tecnm_main)
# ==========================================
MAIN_DB_HOST=$MAIN_DB_HOST_VAL
MAIN_DB_PORT=$MAIN_DB_PORT_VAL
MAIN_DB=$MAIN_DB_VAL
MAIN_DB_USER=$MAIN_DB_USER_VAL
MAIN_DB_PASSWORD=$MAIN_DB_PASSWORD_VAL
MAIN_DB_SSL_MODE=$MAIN_DB_SSL_MODE_VAL

# Réplica de lectura opcional (vacío si instancia única)
DB_READONLY_CONNECTION_STRING=${DB_READONLY_CONNECTION_STRING:-}

# Puertos solo para docker-compose.local-db.yml (desarrollo local)
DB_PORT=$DB_PORT_VAL
DB_REPLICA_PORT=$DB_REPLICA_PORT_VAL

# ==========================================
# Backend .NET 10 y Frontend Vue 3
# ==========================================
BACKEND_PORT=$BACKEND_PORT_VAL
JWT_SECRET_KEY=$JWT_SECRET_KEY_VAL
CORS_ALLOWED_ORIGIN=$CORS_ALLOWED_ORIGIN_VAL
FRONTEND_PORT=$FRONTEND_PORT_VAL

# ==========================================
# Autenticación Delegada (TecNM_LoginControl)
# ==========================================
LOGIN_CONTROL_PORTAL_URL=$LC_PORTAL_VAL
LOGIN_CONTROL_AUTHORIZE_URL=$LC_AUTH_VAL
LOGIN_CONTROL_EXCHANGE_URL=$LC_EXCHANGE_VAL
LOGIN_CONTROL_VALIDATE_SESSION_URL=$LC_VALIDATE_VAL
LOGIN_CONTROL_MODULE_ID=$LC_MODULE_ID_VAL
LOGIN_CONTROL_API_KEY=$LC_API_KEY_VAL
LOGIN_CONTROL_ALLOW_INVALID_CERT=$LC_ALLOW_INVALID_VAL
VITE_LOGIN_CONTROL_URL=$VITE_LC_URL_VAL
EOF

chmod 600 "$ENV_FILE"
echo "[OK] Archivo $ENV_FILE generado con permisos 600."
