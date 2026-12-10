#!/usr/bin/env bash
# ==============================================================================
# TecNM Tutorías — Inicialización Segura de PostgreSQL en Servidor Debian
#
# Propósito:
#   Inicializar y verificar únicamente la base de datos propia (tecnm_tutoring)
#   en una instancia PostgreSQL nativa del host Debian.
#
# Garantías de seguridad:
#   - Escenario A (mínimo privilegio): conecta directo a POSTGRES_DB pre-creada.
#   - Escenario B (CREATEDB): crea únicamente POSTGRES_DB (UTF-8) si no existe.
#   - NUNCA modifica postgresql.conf, pg_hba.conf, firewall ni la BD principal
#     del colegio (tecnm_main).
#   - Guardia anti-destrucción: solo aplica el esquema base si la BD está vacía.
#   - Control de migraciones idempotentes mediante tabla schema_migrations.
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"
DB_DIR="$REPO_ROOT/docs/database"

ENV_FILE="${ENV_FILE:-$REPO_ROOT/.env}"
CLI_HOST=""
CLI_PORT=""
APPLY_MIGRATIONS="${APPLY_MIGRATIONS:-0}"
VERIFY_TRIGGERS=0
CHECK_DOCKER_NET=0

usage() {
  cat <<'EOF'
Uso: bash docs/database/scripts/init-host-db.sh [opciones]

Opciones:
  --env-file <ruta>     Archivo .env a cargar (por defecto: .env en la raíz).
  --host <host>         Sobrescribe host PostgreSQL para la conexión CLI.
  --port <puerto>       Sobrescribe puerto PostgreSQL para la conexión CLI.
  --apply-migrations    Aplica migraciones incrementales pendientes (20, 21, 22).
  --verify-triggers     Ejecuta prueba funcional de triggers en transacción con ROLLBACK.
  --check-docker-net    Verifica conectividad Docker -> PostgreSQL del host.
  -h, --help            Muestra esta ayuda.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env-file)
      [[ $# -ge 2 ]] || { echo "[ERROR] --env-file requiere una ruta." >&2; exit 2; }
      ENV_FILE="$2"; shift 2 ;;
    --host)
      [[ $# -ge 2 ]] || { echo "[ERROR] --host requiere un valor." >&2; exit 2; }
      CLI_HOST="$2"; shift 2 ;;
    --port)
      [[ $# -ge 2 ]] || { echo "[ERROR] --port requiere un puerto." >&2; exit 2; }
      CLI_PORT="$2"; shift 2 ;;
    --apply-migrations)
      APPLY_MIGRATIONS=1; shift ;;
    --verify-triggers)
      VERIFY_TRIGGERS=1; shift ;;
    --check-docker-net)
      CHECK_DOCKER_NET=1; shift ;;
    -h|--help)
      usage; exit 0 ;;
    *)
      echo "[ERROR] Opción desconocida: $1" >&2
      usage >&2
      exit 2 ;;
  esac
done

# ------------------------------------------------------------------------------
# Carga y validación de .env (sin imprimir secretos)
# ------------------------------------------------------------------------------
if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] No se encontró el archivo de entorno: $ENV_FILE" >&2
  echo "        Copia .env.example a .env y completa POSTGRES_DB, POSTGRES_USER y POSTGRES_PASSWORD." >&2
  exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

: "${POSTGRES_DB:?Defina POSTGRES_DB en $ENV_FILE}"
: "${POSTGRES_USER:?Defina POSTGRES_USER en $ENV_FILE}"
: "${POSTGRES_PASSWORD:?Defina POSTGRES_PASSWORD en $ENV_FILE}"

if [[ "$POSTGRES_PASSWORD" == *CHANGE_ME* || "$POSTGRES_PASSWORD" == *REPLACE_ME* ]]; then
  echo "[ERROR] POSTGRES_PASSWORD contiene un placeholder (CHANGE_ME/REPLACE_ME) en $ENV_FILE." >&2
  exit 1
fi

# ------------------------------------------------------------------------------
# Localizar cliente psql (PATH o rutas estándar de PostgreSQL en Debian)
# ------------------------------------------------------------------------------
PSQL_BIN="$(command -v psql || true)"
if [[ -z "$PSQL_BIN" ]]; then
  for ver in 19 18 17 16 15; do
    if [[ -x "/usr/lib/postgresql/$ver/bin/psql" ]]; then
      PSQL_BIN="/usr/lib/postgresql/$ver/bin/psql"
      break
    fi
  done
fi

if [[ -z "$PSQL_BIN" ]]; then
  echo "[ERROR] No se encontró 'psql' en el servidor Debian." >&2
  echo "        Instala el cliente con: sudo apt update && sudo apt install -y postgresql-client" >&2
  exit 1
fi

# ------------------------------------------------------------------------------
# Resolución de host/puerto/SSL
# ------------------------------------------------------------------------------
DOCKER_PG_HOST="${POSTGRES_HOST:-host.docker.internal}"
if [[ -n "$CLI_HOST" ]]; then
  PG_HOST="$CLI_HOST"
elif [[ -n "${POSTGRES_HOST_CLI:-}" ]]; then
  PG_HOST="$POSTGRES_HOST_CLI"
elif [[ "$DOCKER_PG_HOST" == "host.docker.internal" ]]; then
  PG_HOST="127.0.0.1"
else
  PG_HOST="$DOCKER_PG_HOST"
fi

PG_PORT="${CLI_PORT:-${POSTGRES_PORT:-5432}}"
PG_MAINT_DB="${POSTGRES_MAINTENANCE_DB:-postgres}"
PG_SSL_MODE="$(echo "${POSTGRES_SSL_MODE:-prefer}" | tr '[:upper:]' '[:lower:]')"
[[ "$PG_SSL_MODE" == "verifyfull" ]] && PG_SSL_MODE="verify-full"

export PGPASSWORD="$POSTGRES_PASSWORD"
export PGSSLMODE="$PG_SSL_MODE"
trap 'unset PGPASSWORD' EXIT

# ------------------------------------------------------------------------------
# Utilidades de diagnóstico y helpers SQL
# ------------------------------------------------------------------------------
diagnose_pg_error() {
  local err="$1"
  echo "[ERROR] Falló la operación contra PostgreSQL ($PG_HOST:$PG_PORT / BD '$POSTGRES_DB'):" >&2
  echo "        $err" >&2
  case "$err" in
    *"password authentication failed"*)
      echo "  [GUÍA] Verifica POSTGRES_USER y POSTGRES_PASSWORD en $ENV_FILE." >&2 ;;
    *"no pg_hba.conf entry"*)
      echo "  [GUÍA] Solicita al DBA habilitar acceso (scram-sha-256) para '$POSTGRES_USER' en pg_hba.conf." >&2 ;;
    *"Connection refused"*|*"could not connect to server"*)
      echo "  [GUÍA] Verifica que PostgreSQL esté activo (systemctl status postgresql) y escuche en $PG_HOST:$PG_PORT." >&2 ;;
    *"permission denied for schema public"*)
      echo "  [GUÍA] El DBA debe otorgar: GRANT USAGE, CREATE ON SCHEMA public TO \"$POSTGRES_USER\";" >&2 ;;
    *"does not exist"*)
      echo "  [GUÍA] La BD '$POSTGRES_DB' o el rol '$POSTGRES_USER' no existe en el servidor." >&2 ;;
    *"SSL"*)
      echo "  [GUÍA] Ajusta POSTGRES_SSL_MODE (disable|prefer|require) en $ENV_FILE según la política del servidor." >&2 ;;
  esac
}

psql_exec() {
  local db="$1"; shift
  "$PSQL_BIN" -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$db" "$@"
}

sha256_file() {
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$1" | awk '{print $1}'
  else
    shasum -a 256 "$1" | awk '{print $1}'
  fi
}

ensure_migrations_table() {
  psql_exec "$POSTGRES_DB" -q <<'SQL'
CREATE TABLE IF NOT EXISTS schema_migrations (
    filename    varchar(255) PRIMARY KEY,
    checksum    varchar(64)  NOT NULL,
    applied_at  timestamptz  NOT NULL DEFAULT CURRENT_TIMESTAMP
);
SQL
}

record_migration() {
  local file="$1"
  local name
  local sum
  name="$(basename "$file")"
  sum="$(sha256_file "$file")"
  psql_exec "$POSTGRES_DB" -q -v fname="$name" -v fsum="$sum" \
    <<< "INSERT INTO schema_migrations (filename, checksum) VALUES (:'fname', :'fsum') ON CONFLICT (filename) DO UPDATE SET checksum = EXCLUDED.checksum;"
}

# ------------------------------------------------------------------------------
# Paso 1: Conectividad y creación de BD propia (Escenario A o B)
# ------------------------------------------------------------------------------
echo "[1/6] Verificando conectividad con '$POSTGRES_DB' en $PG_HOST:$PG_PORT..."
CONN_ERR=""
if ! CONN_ERR="$(psql_exec "$POSTGRES_DB" -tAc "SELECT 1;" 2>&1)"; then
  echo "  [INFO] No se pudo conectar directo a '$POSTGRES_DB'. Evaluando Escenario B (CREATEDB) en '$PG_MAINT_DB'..."
  MAINT_ERR=""
  if ! CAN_CREATE="$(psql_exec "$PG_MAINT_DB" -tAc "SELECT rolcreatedb FROM pg_roles WHERE rolname = current_user;" 2>&1)"; then
    diagnose_pg_error "$CONN_ERR"
    echo "  [DETALLE] Tampoco fue posible consultar '$PG_MAINT_DB': $MAINT_ERR$CAN_CREATE" >&2
    exit 1
  fi
  CAN_CREATE="$(echo "$CAN_CREATE" | tr -d '[:space:]')"
  if [[ "$CAN_CREATE" == "t" ]]; then
    DB_EXISTS="$(psql_exec "$PG_MAINT_DB" -tAc "SELECT 1 FROM pg_database WHERE datname = '$POSTGRES_DB';" | tr -d '[:space:]')"
    if [[ "$DB_EXISTS" != "1" ]]; then
      echo "  [INFO] Creando base de datos propia '$POSTGRES_DB' (UTF-8)..."
      psql_exec "$PG_MAINT_DB" -v dbname="$POSTGRES_DB" <<< "CREATE DATABASE :\"dbname\" ENCODING 'UTF8';"
    fi
  else
    diagnose_pg_error "$CONN_ERR"
    echo "  [GUÍA] Escenario A: solicita al DBA crear '$POSTGRES_DB' y otorgar CONNECT + USAGE/CREATE en schema public." >&2
    exit 1
  fi
fi

# Verificar versión del motor PostgreSQL
PG_VERSION="$(psql_exec "$POSTGRES_DB" -tAc "SHOW server_version;")"
PG_VERSION_NUM="$(psql_exec "$POSTGRES_DB" -tAc "SHOW server_version_num;" | tr -d '[:space:]')"
echo "  [OK] Conectado a PostgreSQL $PG_VERSION ($PG_HOST:$PG_PORT/$POSTGRES_DB)"
if [[ "$PG_VERSION_NUM" -lt 160000 ]]; then
  echo "  [WARN] Se recomienda PostgreSQL 16+ (versión objetivo: 19). Detectado: $PG_VERSION" >&2
fi

# ------------------------------------------------------------------------------
# Paso 2: Validación de permisos mínimos en SCHEMA public
# ------------------------------------------------------------------------------
echo "[2/6] Verificando permisos USAGE y CREATE en SCHEMA public..."
HAS_PERM="$(psql_exec "$POSTGRES_DB" -tAc \
  "SELECT has_schema_privilege(current_user, 'public', 'USAGE') AND has_schema_privilege(current_user, 'public', 'CREATE');" | tr -d '[:space:]')"
if [[ "$HAS_PERM" != "t" ]]; then
  echo "[ERROR] El rol '$POSTGRES_USER' carece de USAGE/CREATE en SCHEMA public de '$POSTGRES_DB'." >&2
  echo "        Solicita al DBA ejecutar: GRANT USAGE, CREATE ON SCHEMA public TO \"$POSTGRES_USER\";" >&2
  exit 1
fi
echo "  [OK] Permisos verificados en SCHEMA public."

# ------------------------------------------------------------------------------
# Paso 3: Guardia anti-destrucción e inicialización / migraciones
# ------------------------------------------------------------------------------
echo "[3/6] Evaluando estado del esquema (guardia anti-destrucción)..."
CORE_COUNT="$(psql_exec "$POSTGRES_DB" -tAc \
  "SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_name='tutoring_deliverables';" | tr -d '[:space:]')"

MIGRATION_FILES=(
  "$DB_DIR/20_single_tutor_group_per_period.sql"
  "$DB_DIR/21_audit_log_triggers.sql"
  "$DB_DIR/22_external_identity_users.sql"
  "$DB_DIR/23_tutor_group_students.sql"
)

if [[ "$CORE_COUNT" == "0" ]]; then
  echo "  [INFO] Base vacía detectada. Aplicando estructura de users (sin usuarios demo) y 02_tutoring.sql..."
  psql_exec "$POSTGRES_DB" -q -f "$DB_DIR/22_external_identity_users.sql"
  psql_exec "$POSTGRES_DB" -q -f "$DB_DIR/02_tutoring.sql"

  ensure_migrations_table
  record_migration "$DB_DIR/22_external_identity_users.sql"
  record_migration "$DB_DIR/02_tutoring.sql"
  record_migration "$DB_DIR/20_single_tutor_group_per_period.sql"
  record_migration "$DB_DIR/21_audit_log_triggers.sql"
  record_migration "$DB_DIR/23_tutor_group_students.sql"
  echo "  [OK] Esquema base aplicado y registrado en schema_migrations."
else
  echo "  [OK] Esquema existente detectado (guardia anti-destrucción activa; no se re-aplica 02_tutoring.sql)."
  if [[ "$APPLY_MIGRATIONS" == "1" ]]; then
    ensure_migrations_table
    APPLIED_NOW=0
    for mig in "${MIGRATION_FILES[@]}"; do
      [[ -f "$mig" ]] || continue
      fname="$(basename "$mig")"
      fsum="$(sha256_file "$mig")"
      prev_sum="$(psql_exec "$POSTGRES_DB" -tAc "SELECT checksum FROM schema_migrations WHERE filename = '$fname';" | tr -d '[:space:]')"
      if [[ -z "$prev_sum" || "$prev_sum" != "$fsum" ]]; then
        echo "  [INFO] Aplicando migración idempotente: $fname..."
        psql_exec "$POSTGRES_DB" -q -f "$mig"
        record_migration "$mig"
        APPLIED_NOW=$((APPLIED_NOW + 1))
      else
        echo "  [SKIP] Ya aplicada sin cambios: $fname"
      fi
    done
    echo "  [OK] Migraciones verificadas ($APPLIED_NOW aplicadas en esta ejecución)."
  else
    echo "  [INFO] Usa --apply-migrations si deseas aplicar migraciones incrementales pendientes."
  fi
fi

# Modo autónomo (sin BD escolar externa): si MAIN_DB está vacío o coincide con POSTGRES_DB,
# asegura las 6 tablas de catálogo (periodos, carreras, etc.) dentro de POSTGRES_DB.
if [[ -z "${MAIN_DB:-}" || "${MAIN_DB:-}" == "$POSTGRES_DB" ]]; then
  if [[ -f "$DB_DIR/24_standalone_catalogs.sql" ]]; then
    ensure_migrations_table
    cat_sum="$(sha256_file "$DB_DIR/24_standalone_catalogs.sql")"
    prev_cat="$(psql_exec "$POSTGRES_DB" -tAc "SELECT checksum FROM schema_migrations WHERE filename = '24_standalone_catalogs.sql';" | tr -d '[:space:]')"
    if [[ -z "$prev_cat" || "$prev_cat" != "$cat_sum" ]]; then
      echo "  [INFO] Modo autónomo (sin MAIN_DB separada): aplicando catálogos base (24_standalone_catalogs.sql)..."
      psql_exec "$POSTGRES_DB" -q -f "$DB_DIR/24_standalone_catalogs.sql"
      record_migration "$DB_DIR/24_standalone_catalogs.sql"
    fi
  fi
fi

# ------------------------------------------------------------------------------
# Paso 4: Verificación estructural de tablas, funciones y triggers
# ------------------------------------------------------------------------------
echo "[4/6] Verificando integridad estructural (tablas, funciones y triggers)..."
TABLE_COUNT="$(psql_exec "$POSTGRES_DB" -tAc \
  "SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_type='BASE TABLE' AND table_name NOT IN ('schema_migrations','periodos','departamentos','carreras','asignaturas','docentes','alumnos');" | tr -d '[:space:]')"
UPDATED_AT_TRIGGERS="$(psql_exec "$POSTGRES_DB" -tAc \
  "SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname LIKE '%_updated_at';" | tr -d '[:space:]')"
AUDIT_TRIGGERS="$(psql_exec "$POSTGRES_DB" -tAc \
  "SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname LIKE 'trg_audit_%';" | tr -d '[:space:]')"
FUNC_COUNT="$(psql_exec "$POSTGRES_DB" -tAc \
  "SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname='public' AND p.proname IN ('update_updated_at_column', 'fn_audit_trigger');" | tr -d '[:space:]')"

echo "  - Tablas de dominio:        $TABLE_COUNT (esperadas: 12)"
echo "  - Funciones de trigger:     $FUNC_COUNT (esperadas: 2)"
echo "  - Triggers updated_at:      $UPDATED_AT_TRIGGERS (esperados: 10)"
echo "  - Triggers de auditoría:    $AUDIT_TRIGGERS (esperados: 11)"

if [[ "$TABLE_COUNT" -lt 12 || "$FUNC_COUNT" -lt 2 || "$UPDATED_AT_TRIGGERS" -lt 10 || "$AUDIT_TRIGGERS" -lt 11 ]]; then
  echo "[ERROR] Integridad estructural incompleta en '$POSTGRES_DB'. Ejecuta con --apply-migrations o revisa los logs." >&2
  exit 1
fi
echo "  [OK] Integridad estructural verificada."

# ------------------------------------------------------------------------------
# Paso 5 (Opcional): Prueba funcional de triggers en transacción con ROLLBACK
# ------------------------------------------------------------------------------
if [[ "$VERIFY_TRIGGERS" == "1" ]]; then
  echo "[5/6] Ejecutando prueba funcional de triggers (transacción con ROLLBACK, sin datos residuales)..."
  psql_exec "$POSTGRES_DB" <<'SQL'
BEGIN;
DO $$
DECLARE
  v_deliv_id uuid;
  v_updated_at timestamptz;
  v_audit_count integer;
  v_leaked_pwd boolean;
BEGIN
  INSERT INTO users (username, email, password, name, role, docente_clave)
  VALUES ('__smoke_trigger_user', '__smoke_trigger@monclova.tecnm.mx', 'smoke-secret', 'Smoke Test', 'User', 'SMK01');

  SELECT (COALESCE(new_data, '{}'::jsonb) ? 'password')
    INTO v_leaked_pwd
  FROM tutoring_audit_log
  WHERE table_name = 'users' AND action = 'INSERT'
  ORDER BY id DESC LIMIT 1;

  IF v_leaked_pwd IS DISTINCT FROM false THEN
    RAISE EXCEPTION 'Fallo de seguridad: fn_audit_trigger expuso users.password en tutoring_audit_log.';
  END IF;

  INSERT INTO tutoring_deliverables (docente_clave, periodo_id, report_type, reporting_month, status, created_by, created_ip)
  VALUES ('SMK01', 99999, 'PlanTrabajo', 2, 'OnTime', '__smoke@monclova.tecnm.mx', '127.0.0.1')
  RETURNING id INTO v_deliv_id;

  UPDATE tutoring_deliverables
  SET status = 'Late', updated_by = '__coord@monclova.tecnm.mx', updated_ip = '127.0.0.1'
  WHERE id = v_deliv_id
  RETURNING updated_at INTO v_updated_at;

  IF v_updated_at IS NULL THEN
    RAISE EXCEPTION 'Fallo de trigger: update_updated_at_column() no pobló updated_at.';
  END IF;

  -- No-op update: no debe insertar fila adicional en tutoring_audit_log
  UPDATE tutoring_deliverables SET status = 'Late' WHERE id = v_deliv_id;

  SELECT count(*) INTO v_audit_count
  FROM tutoring_audit_log
  WHERE table_name = 'tutoring_deliverables' AND record_id = v_deliv_id::text;

  IF v_audit_count <> 2 THEN
    RAISE EXCEPTION 'Fallo de trigger: se esperaban 2 filas de auditoría (INSERT+UPDATE), obtenidas: %.', v_audit_count;
  END IF;

  RAISE NOTICE 'Prueba funcional de triggers superada (updated_at, fn_audit_trigger, no-op skip y redacción de password).';
END $$;
ROLLBACK;
SQL
  echo "  [OK] Triggers verificados en vivo y transacción revertida limpiamente."
else
  echo "[5/6] Prueba funcional de triggers omitida (usa --verify-triggers para ejecutarla)."
fi

# ------------------------------------------------------------------------------
# Paso 6 (Opcional): Verificación de red Docker -> PostgreSQL del host
# ------------------------------------------------------------------------------
if [[ "$CHECK_DOCKER_NET" == "1" ]]; then
  echo "[6/6] Verificando conectividad desde contenedor Docker hacia PostgreSQL ($DOCKER_PG_HOST:$PG_PORT)..."
  if ! command -v docker >/dev/null 2>&1; then
    echo "[ERROR] Docker no está disponible en este servidor para --check-docker-net." >&2
    exit 1
  fi
  docker run --rm \
    --add-host=host.docker.internal:host-gateway \
    -e PGPASSWORD="$POSTGRES_PASSWORD" \
    -e PGSSLMODE="$PG_SSL_MODE" \
    postgres:19-alpine \
    psql -h "$DOCKER_PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "SELECT 'docker_net_ok';"
  echo "  [OK] Conectividad Docker -> PostgreSQL del host verificada."
else
  echo "[6/6] Prueba de red Docker omitida (usa --check-docker-net para validarla)."
fi

echo "[OK] Inicialización de '$POSTGRES_DB' completada (sin modificar BDs internas ni configuración del motor)."
