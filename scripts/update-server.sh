#!/usr/bin/env bash
# ==============================================================================
# TecNM Tutorías — Actualización Segura del Servidor (Git + Migraciones + Docker)
#
# Flujo:
#   1. Verifica que no existan cambios locales sin confirmar en Git.
#   2. (Opcional --backup) Genera respaldo lógico previo de PostgreSQL.
#   3. Descarga nuevos cambios con `git pull --ff-only` (sin merge commits).
#   4. Si hubo cambios (o con --force-rebuild), ejecuta scripts/deploy-server.sh:
#      - Aplica únicamente migraciones SQL nuevas vía schema_migrations.
#      - Reconstruye y reinicia contenedores (backend y frontend).
#      - Verifica respuesta HTTP 200 en /api/health.
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

ENV_FILE="${ENV_FILE:-$REPO_ROOT/.env}"
BRANCH=""
FORCE_REBUILD=0
RUN_BACKUP=0
LOCAL_DB=0
SKIP_DB_INIT=0
VERIFY_TRIGGERS=0

usage() {
  cat <<'EOF'
Uso: bash scripts/update-server.sh [opciones]

Opciones:
  --branch <rama>       Rama remota a actualizar (por defecto: rama actual).
  --backup              Ejecuta respaldo lógico (backup_full.sh) antes de actualizar.
  --force-rebuild       Reconstruye contenedores aunque no haya nuevos commits.
  --local-db            Modo desarrollo local (docker-compose.local-db.yml).
  --skip-db-init        Omite migraciones de PostgreSQL en host.
  --verify-triggers     Ejecuta prueba funcional de triggers (ROLLBACK) al migrar.
  --env-file <ruta>     Archivo .env a usar (por defecto: .env en la raíz).
  -h, --help            Muestra esta ayuda.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --branch)
      [[ $# -ge 2 ]] || { echo "[ERROR] --branch requiere el nombre de la rama." >&2; exit 2; }
      BRANCH="$2"; shift 2 ;;
    --env-file)
      [[ $# -ge 2 ]] || { echo "[ERROR] --env-file requiere una ruta." >&2; exit 2; }
      ENV_FILE="$2"; shift 2 ;;
    --backup) RUN_BACKUP=1; shift ;;
    --force-rebuild) FORCE_REBUILD=1; shift ;;
    --local-db) LOCAL_DB=1; shift ;;
    --skip-db-init) SKIP_DB_INIT=1; shift ;;
    --verify-triggers) VERIFY_TRIGGERS=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *)
      echo "[ERROR] Opción desconocida: $1" >&2
      usage >&2
      exit 2 ;;
  esac
done

cd "$REPO_ROOT"

if ! git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  echo "[ERROR] $REPO_ROOT no es un repositorio Git." >&2
  exit 1
fi

echo "[1/4] Verificando estado del repositorio Git..."
if [[ -n "$(git status --porcelain --untracked-files=no)" ]]; then
  echo "[ERROR] Hay cambios locales sin confirmar en archivos rastreados." >&2
  echo "        Revisa con 'git status' y resuélvelos antes de actualizar el servidor." >&2
  exit 1
fi

CURRENT_BRANCH="$(git rev-parse --abbrev-ref HEAD)"
TARGET_BRANCH="${BRANCH:-$CURRENT_BRANCH}"
BEFORE_SHA="$(git rev-parse --short HEAD)"
echo "  [INFO] Rama: $TARGET_BRANCH | Commit actual: $BEFORE_SHA"

if [[ "$RUN_BACKUP" -eq 1 ]]; then
  echo "[1.5/4] Generando respaldo lógico previo de PostgreSQL..."
  if [[ -f "$REPO_ROOT/docs/database/scripts/backup_full.sh" ]]; then
    BACKUP_ARGS=(--env-file "$ENV_FILE")
    [[ "$LOCAL_DB" -eq 1 ]] && BACKUP_ARGS+=(--docker)
    bash "$REPO_ROOT/docs/database/scripts/backup_full.sh" "${BACKUP_ARGS[@]}"
  else
    echo "[WARN] No se encontró docs/database/scripts/backup_full.sh; continuando sin respaldo automático." >&2
  fi
fi

echo "[2/4] Descargando cambios desde origin/$TARGET_BRANCH..."
git fetch origin "$TARGET_BRANCH"
if [[ "$TARGET_BRANCH" != "$CURRENT_BRANCH" ]]; then
  git checkout "$TARGET_BRANCH"
fi
git pull --ff-only origin "$TARGET_BRANCH"

AFTER_SHA="$(git rev-parse --short HEAD)"
if [[ "$BEFORE_SHA" == "$AFTER_SHA" && "$FORCE_REBUILD" -eq 0 ]]; then
  echo "[OK] Ya estás en la última versión ($AFTER_SHA). No se requiere reconstruir contenedores."
  echo "     Usa --force-rebuild si deseas reconstruir igualmente."
  exit 0
fi

echo "[3/4] Cambios recibidos ($BEFORE_SHA -> $AFTER_SHA):"
if [[ "$BEFORE_SHA" != "$AFTER_SHA" ]]; then
  git log --oneline "${BEFORE_SHA}..${AFTER_SHA}" | sed 's/^/  - /'
else
  echo "  - Reconstrucción forzada (--force-rebuild)."
fi

echo "[4/4] Aplicando migraciones pendientes y reconstruyendo contenedores..."
DEPLOY_ARGS=(--env-file "$ENV_FILE")
[[ "$LOCAL_DB" -eq 1 ]] && DEPLOY_ARGS+=(--local-db)
[[ "$SKIP_DB_INIT" -eq 1 ]] && DEPLOY_ARGS+=(--skip-db-init)
[[ "$VERIFY_TRIGGERS" -eq 1 ]] && DEPLOY_ARGS+=(--verify-triggers)

bash "$SCRIPT_DIR/deploy-server.sh" "${DEPLOY_ARGS[@]}"

echo "[OK] Servidor actualizado a $AFTER_SHA y verificado."
