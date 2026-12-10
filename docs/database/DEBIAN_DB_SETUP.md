# Despliegue de Base de Datos y Contenedores en Servidor Debian

> Guía operativa para inicializar PostgreSQL nativo (`tecnm_tutoring`) en un servidor **Debian** y levantar el stack (`backend` + `frontend`) con Docker Compose.
> Referencia de diseño alineada con el patrón institucional de despliegue (`init-host-db.sh` + `deploy-server.sh`).

---

## 1. Arquitectura en Servidor Debian

- **PostgreSQL nativo en host Debian** (versión recomendada **18**, mínima **16+**):
  - `tecnm_tutoring` (**Read/Write**): base de datos exclusiva del Sistema de Tutorías (11 tablas de dominio + `schema_migrations`).
  - `tecnm_main` (**Read-Only**): base de datos escolar institucional existente. **Nunca** es creada ni modificada por estos scripts.
- **Contenedores Docker (`docker-compose.yml`)**:
  - `backend` (.NET 10) y `frontend` (Vue 3 / Nginx) se conectan al PostgreSQL del host vía `host.docker.internal:host-gateway`.

---

## 2. Requisitos Previos en Debian

```bash
# 1. Cliente PostgreSQL (si no está instalado junto con el servidor)
sudo apt update && sudo apt install -y postgresql-client curl

# 2. Verificar Docker Engine y plugin Compose v2
docker --version
docker compose version
```

Configurar variables de entorno a partir de la plantilla:

```bash
cp .env.example .env
chmod 600 .env
```

Variables mínimas obligatorias en `.env` (sin placeholders `CHANGE_ME`/`REPLACE_ME`):

| Variable | Ejemplo | Descripción |
| :--- | :--- | :--- |
| `POSTGRES_HOST` | `host.docker.internal` | Host que usan los contenedores hacia el servidor Debian |
| `POSTGRES_PORT` | `5432` | Puerto de PostgreSQL en el host |
| `POSTGRES_DB` | `tecnm_tutoring` | Base de datos exclusiva de Tutorías |
| `POSTGRES_USER` | `tecnm_app` | Rol de aplicación en PostgreSQL |
| `POSTGRES_PASSWORD` | `<contraseña-segura>` | Contraseña del rol `tecnm_app` |
| `POSTGRES_SSL_MODE` | `prefer` | `disable`, `prefer`, `require` o `verify-full` |
| `MAIN_DB_NAME` | `tecnm_main` | Base escolar institucional (solo lectura) |
| `JWT_SECRET_KEY` | `<mínimo 32 bytes UTF-8>` | Clave HMAC-SHA256 para cookies `HttpOnly` |
| `FRONTEND_PORT` | `6100` | Puerto expuesto en el servidor |

---

## 3. Preparación Inicial por el DBA (Una Sola Vez)

El script `init-host-db.sh` soporta dos escenarios y **nunca** modifica `postgresql.conf`, `pg_hba.conf`, reglas de firewall ni la BD `tecnm_main`.

### Escenario A — Mínimo privilegio (Recomendado en producción)

El DBA crea el rol y la base de datos antes de ejecutar el script:

```sql
CREATE ROLE tecnm_app WITH LOGIN PASSWORD '<contraseña-segura>';
CREATE DATABASE tecnm_tutoring ENCODING 'UTF8';

\c tecnm_tutoring
GRANT CONNECT ON DATABASE tecnm_tutoring TO tecnm_app;
GRANT USAGE, CREATE ON SCHEMA public TO tecnm_app;
```

> **Nota sobre `pgcrypto`:** `02_tutoring.sql` tolera la ausencia de `CREATE ON DATABASE` y utiliza `gen_random_uuid()` nativa de PostgreSQL 13+, por lo que el Escenario A funciona sin elevar privilegios.

### Escenario B — Rol con `CREATEDB`

Si el rol `tecnm_app` ya existe con atributo `CREATEDB`, `init-host-db.sh` detecta que `tecnm_tutoring` no existe y la crea automáticamente en `UTF8`.

### Permiso de lectura en `tecnm_main`

Para que el backend resuelva catálogos institucionales (docentes, alumnos, periodos, materias):

```sql
\c tecnm_main
GRANT CONNECT ON DATABASE tecnm_main TO tecnm_app;
GRANT USAGE ON SCHEMA public TO tecnm_app;
GRANT SELECT ON ALL TABLES IN SCHEMA public TO tecnm_app;
```

### Acceso desde contenedores Docker (si aplica)

Asegurar con el DBA que PostgreSQL en Debian escuche en la interfaz de red de Docker (`listen_addresses`) y que `pg_hba.conf` permita autenticación `scram-sha-256` desde la subred de Docker para `tecnm_app` sobre `tecnm_tutoring` y `tecnm_main`.

---

## 4. Funcionamiento de `docs/database/scripts/init-host-db.sh`

El script [`init-host-db.sh`](./scripts/init-host-db.sh) ejecuta 6 etapas secuenciales con `set -euo pipefail`:

1. **Validación y conectividad `[1/6]`**: carga `.env` sin imprimir secretos, localiza `psql` en `PATH` o `/usr/lib/postgresql/<ver>/bin/psql`, verifica conexión a `POSTGRES_DB` (o la crea si aplica Escenario B), reporta la versión del motor y diagnostica errores comunes (`pg_hba.conf`, credenciales, SSL, puerto).
2. **Permisos mínimos `[2/6]`**: valida `USAGE` y `CREATE` sobre `SCHEMA public`.
3. **Guardia anti-destrucción y migraciones `[3/6]`**:
   - **BD vacía** (no existe `tutoring_deliverables`): aplica `22_external_identity_users.sql` (tabla `users` limpia, sin usuarios demo) y `02_tutoring.sql` (10 tablas de tutorías + índices + triggers), y registra la línea base con SHA-256 en `schema_migrations`.
   - **BD existente**: **no** re-ejecuta `02_tutoring.sql`. Con `--apply-migrations` aplica solo migraciones idempotentes pendientes (`20`, `21`, `22`) cuyo checksum haya cambiado o no figure en `schema_migrations`.
4. **Verificación estructural `[4/6]`**: confirma exactamente:
   - **11 tablas de dominio** (`users` + 10 tablas `tutoring_*`).
   - **2 funciones de automatización**: `update_updated_at_column()` y `fn_audit_trigger()`.
   - **9 triggers `BEFORE UPDATE`** (`*_updated_at`) para actualización automática de `updated_at`.
   - **10 triggers `AFTER INSERT OR UPDATE OR DELETE`** (`trg_audit_*`) que alimentan `tutoring_audit_log` (redactando `users.password` y `tutoring_deliverable_photo_evidence.content`, omitiendo updates sin cambios reales).
5. **Prueba funcional de triggers `[5/6]`** (`--verify-triggers`): ejecuta `INSERT`/`UPDATE`/no-op `UPDATE` dentro de una transacción con `ROLLBACK` final, validando en vivo `update_updated_at_column()` y `fn_audit_trigger()` sin dejar datos residuales.
6. **Prueba de red Docker `[6/6]`** (`--check-docker-net`): lanza un contenedor efímero `postgres:19-alpine` con `--add-host=host.docker.internal:host-gateway` para comprobar que el backend podrá alcanzar el PostgreSQL del host.

### Opciones CLI disponibles

```text
--env-file <ruta>     Archivo .env a cargar (por defecto: .env en la raíz).
--host <host>         Sobrescribe host PostgreSQL para la conexión CLI.
--port <puerto>       Sobrescribe puerto PostgreSQL para la conexión CLI.
--apply-migrations    Aplica migraciones incrementales pendientes (20, 21, 22).
--verify-triggers     Prueba funcional de triggers con ROLLBACK (sin datos residuales).
--check-docker-net    Verifica conectividad desde Docker hacia PostgreSQL del host.
-h, --help            Muestra ayuda.
```

---

## 5. Instrucciones Paso a Paso en el Servidor Debian

### A. Inicializar solo la base de datos y verificar triggers

```bash
# Primera inicialización + verificación de triggers y red Docker
bash docs/database/scripts/init-host-db.sh --verify-triggers --check-docker-net
```

### B. Aplicar migraciones incrementales en una BD ya existente

```bash
bash docs/database/scripts/init-host-db.sh --apply-migrations
```

### C. Instalación rápida y despliegue unificado (`scripts/setup-env.sh` + `scripts/deploy-server.sh`)

Si aún no tienes `.env`, `deploy-server.sh` lanza automáticamente el asistente [`scripts/setup-env.sh`](../../scripts/setup-env.sh) (autogenera `JWT_SECRET_KEY`, aplica `chmod 600` y autocompleta URLs de `TecNM_LoginControl`):

```bash
# 1. Despliegue guiado completo en servidor Debian (crea .env si falta -> inicializa/migra BD -> levanta Docker -> verifica /api/health)
bash scripts/deploy-server.sh

# 2. Mismo flujo con prueba en vivo de triggers y conectividad Docker -> Host
bash scripts/deploy-server.sh --verify-triggers --check-docker-net

# 3. Reconfigurar .env interactivamente y reconstruir
bash scripts/deploy-server.sh --configure

# 4. Arranque rápido en desarrollo local con PostgreSQL 19 en Docker (sin preguntas si falta .env)
bash scripts/deploy-server.sh --local-db --auto-env

# 5. Consultar estado / salud o detener contenedores (sin borrar volúmenes)
bash scripts/deploy-server.sh --status
bash scripts/deploy-server.sh --down
```

Si la base de datos ya fue inicializada previamente y solo se requiere reconstruir contenedores:

```bash
bash scripts/deploy-server.sh --skip-db-init
```

### D. Actualizar la aplicación con nuevos cambios (`scripts/update-server.sh`)

Cuando haya nuevos commits o migraciones SQL en Git:

```bash
# Actualización estándar: git pull --ff-only -> migraciones SQL nuevas -> rebuild Docker -> /api/health
bash scripts/update-server.sh

# Recomendado en producción: con respaldo previo de BD y verificación de triggers
bash scripts/update-server.sh --backup --verify-triggers

# Actualizar una rama específica o forzar rebuild
bash scripts/update-server.sh --branch main --force-rebuild
```

### E. Verificación posterior al despliegue

```bash
# Estado de contenedores
docker compose -f docker-compose.yml --env-file .env ps

# Salud del API a través del proxy frontend
curl -i http://127.0.0.1:${FRONTEND_PORT:-6100}/api/health

# Logs recientes si algún servicio falla
docker compose -f docker-compose.yml --env-file .env logs --tail=50 backend frontend
```
