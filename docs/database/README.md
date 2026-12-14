# Base de Datos (`docs/database/`) — Estructura Organizada

> Índice técnico de scripts operativos, migraciones, automatización, diagramas y referencia legacy (**base de datos 100% autónoma `tecnm_tutoring`**, PostgreSQL 19).

---

## Estructura de Carpetas

```text
docs/database/
├── README.md                              ← Este índice
├── DIAGRAMA_ER_TUTORIAS.md                ← Diagrama E-R vigente (18 tablas + 33 triggers)
├── DEBIAN_DB_SETUP.md                     ← Guía de instalación en PostgreSQL nativo (Debian)
├── DR_PLAN.md                             ← Plan de Recuperación ante Desastres (RTO / RPO)
│
├── 02_tutoring.sql                        ← [PRODUCCIÓN] Esquema base consolidado (16 tablas base + 29 triggers)
├── 20_single_tutor_group_per_period.sql   ← [PRODUCCIÓN] Migración idempotente (1 grupo activo por tutor/periodo)
├── 21_audit_log_triggers.sql              ← [PRODUCCIÓN] Migración idempotente (tutoring_audit_log + triggers)
├── 22_external_identity_users.sql         ← [PRODUCCIÓN] Migración idempotente (users para TecNM_LoginControl)
├── 23_tutor_group_students.sql            ← [PRODUCCIÓN] Migración idempotente (lista de alumnos por grupo)
├── 24_standalone_tutoring_db.sql          ← [PRODUCCIÓN] Migración idempotente (catálogos nativos: periodos, carreras, materias)
├── 25_tutoring_students_master.sql        ← [PRODUCCIÓN] Migración idempotente (padrón maestro de alumnos `tutoring_students`)
├── 26_allow_pending_user_role.sql         ← [PRODUCCIÓN] Migración idempotente (permite rol `'Pending'` en `ck_users_role`)
├── 27_pending_user_rejections.sql         ← [PRODUCCIÓN] Migración idempotente (historial de rechazos `tutoring_pending_user_rejections`)
├── 28_structured_group_students.sql       ← [PRODUCCIÓN] Migración idempotente (3 columnas de nombre + `is_repeating_semester`)
├── 29_tutor_group_subjects.sql            ← [PRODUCCIÓN] Migración idempotente (asignaturas por grupo `tutoring_group_subjects`, máx. 10)
├── 30_reviewer_role_and_signatures.sql    ← [PRODUCCIÓN] Migración idempotente (rol `'Reviewer'`, firmas digitales y verificación/firma)
│
├── 00_replication_hba.sh                  ← [DOCKER LOCAL] Habilita replicación streaming en pg_hba.conf
├── 01_users.sql                           ← [DOCKER LOCAL] Estructura limpia de tabla users (sin datos demo)
│
├── migrations/                            ← Migraciones históricas incrementales (04..07, 09..19)
├── scripts/                               ← Automatización operativa (init host, backup completo/incremental, restore)
└── examples/                              ← Referencia legacy SET_MX (NO operativos / sin seeds demo)
```

---

## 1. Scripts Operativos de Producción (Raíz de `docs/database/`)

| Archivo | Propósito | Usado por |
| :--- | :--- | :--- |
| `02_tutoring.sql` | Esquema consolidado de las **16 tablas de `tecnm_tutoring`** (10 operativas + `tutoring_students` + 3 catálogos nativos + `tutoring_audit_log`, junto con `users`), índices, `update_updated_at_column()`, `fn_audit_trigger()`, 14 triggers `BEFORE UPDATE` y 15 triggers `AFTER INSERT/UPDATE/DELETE`. | `scripts/init-host-db.sh` · `docker-compose.local-db.yml` |
| `22_external_identity_users.sql` | Crea/adapta `users` para identidad externa con `TecNM_LoginControl` (`external_id`, `password` nullable, `docente_clave`). | `scripts/init-host-db.sh` · `docker-compose.local-db.yml` |
| `30_reviewer_role_and_signatures.sql` | Amplía `ck_users_role` con `'Reviewer'`, agrega `signature_image` (≤ 2 MB) en `users` y columnas `verified_*` / `coordinator_signed_*` en `tutoring_deliverables`. | Migración incremental (`psql`) |
| `29_tutor_group_subjects.sql` | Crea `tutoring_group_subjects` (máx. 10 asignaturas por grupo, clave única activa) con auditoría y triggers. | Migración incremental (`psql`) |
| `28_structured_group_students.sql` | Agrega `first_names`, `paternal_last_name`, `maternal_last_name` e `is_repeating_semester` a `tutoring_group_students` con backfill. | Migración incremental (`psql`) |
| `27_pending_user_rejections.sql` | Crea `tutoring_pending_user_rejections` (FK `users.id`) para historial auditado de rechazos con motivo. | Migración incremental (`psql`) |
| `26_allow_pending_user_role.sql` | Actualiza `ck_users_role` en `users` para permitir `('Admin', 'User', 'Pending')` en altas automáticas por `TecNM_LoginControl`. | `scripts/init-host-db.sh --apply-migrations` |
| `25_tutoring_students_master.sql` | Crea la tabla maestra `tutoring_students` (PK `matricula`, FK a `tutoring_careers`), sus triggers y backfill desde `tutoring_group_students` (ya integrada en `02_tutoring.sql`). | `scripts/init-host-db.sh --apply-migrations` |
| `24_standalone_tutoring_db.sql` | Crea los catálogos nativos (`tutoring_academic_periods`, `tutoring_careers`, `tutoring_subjects`), catálogo base institucional y sus triggers (ya integrada en `02_tutoring.sql`). | `scripts/init-host-db.sh --apply-migrations` |
| `23_tutor_group_students.sql` | Crea `tutoring_group_students` para listas de alumnos por grupo del tutor (ya integrada en `02_tutoring.sql`). | `scripts/init-host-db.sh --apply-migrations` |
| `21_audit_log_triggers.sql` | Migración idempotente de `tutoring_audit_log` + `fn_audit_trigger()` + triggers de auditoría (ya integrada en `02_tutoring.sql`). | `scripts/init-host-db.sh --apply-migrations` |
| `20_single_tutor_group_per_period.sql` | Migración idempotente para garantizar 1 grupo activo por tutor/periodo (ya integrada en `02_tutoring.sql`). | `scripts/init-host-db.sh --apply-migrations` |

---

## 2. Scripts Exclusivos de Desarrollo Local (`docker-compose.local-db.yml`)

> **No ejecutar en servidor de producción.** Solo se montan en `/docker-entrypoint-initdb.d/` al levantar el entorno local con `docker compose -f docker-compose.yml -f docker-compose.local-db.yml up -d`.

| Archivo | Propósito |
| :--- | :--- |
| `00_replication_hba.sh` | Configura regla `host replication` en `pg_hba.conf` del contenedor `tecnm-db` para `tecnm-db-replica`. |
| `01_users.sql` | Crea la estructura limpia de `users` compatible con `TecNM_LoginControl` (sin usuarios demo). En producción se usa `22_external_identity_users.sql`. |

---

## 3. Automatización Operativa (`docs/database/scripts/`)

| Archivo | Propósito |
| :--- | :--- |
| `scripts/init-host-db.sh` · `init-host-db.ps1` | Inicialización segura de `tecnm_tutoring` en PostgreSQL nativo del host (Escenario A/B, guardia anti-destrucción, `schema_migrations`, `--apply-migrations`, `--verify-triggers`, `--check-docker-net`). Nunca toca otras BDs ni `pg_hba.conf`. |
| `scripts/backup_full.sh` · `backup_full.ps1` | Respaldo lógico completo (`pg_dump -Fc -Z 6`) de `tecnm_tutoring`, validación con `pg_restore --list` y rotación (`RETENTION_DAYS`, default 7). |
| `scripts/backup_incremental.sh` · `backup_incremental.ps1` | Respaldo físico base/incremental PG 19 (`pg_basebackup -Ft -z -X stream` + `--incremental` cuando `summarize_wal=on`). |
| `scripts/restore_backup.sh` · `restore_backup.ps1` | Restauración controlada de archivos `.dump` con verificación previa y confirmación explícita. |

---

## 4. Migraciones Históricas (`docs/database/migrations/`)

Contiene las 15 migraciones incrementales previas (`04_plan_trabajo_capture.sql` a `07_monthly_follow_up_assignment.sql` y `09_final_follow_up_assignment.sql` a `19_referrals_area_catalog.sql`). **Todas ya están consolidadas dentro de `02_tutoring.sql`**.

---

## 5. Referencia Legacy (`docs/database/examples/`)

> **Carpeta aislada de material NO operativo.** Ningún archivo aquí se monta en Docker ni se ejecuta en producción. No contiene seeds ni datos demo.

---

## 6. Documentación y Diagramas Vigentes

| Archivo | Contenido |
| :--- | :--- |
| [`DIAGRAMA_ER_TUTORIAS.md`](./DIAGRAMA_ER_TUTORIAS.md) | **Diagrama E-R oficial vigente** (`tecnm_tutoring` autónoma · 18 tablas + 33 triggers). |
| [`DEBIAN_DB_SETUP.md`](./DEBIAN_DB_SETUP.md) | Guía de instalación en servidor Debian con PostgreSQL nativo y despliegue con `scripts/deploy-server.sh`. |
| [`DR_PLAN.md`](./DR_PLAN.md) | Plan de Recuperación ante Desastres (RTO, RPO, incidentes SEV-1/2/3, pasos de recuperación y matriz de roles). |
| [`../specs/especificaciones_de_base_de_datos.md`](../specs/especificaciones_de_base_de_datos.md) | Especificación arquitectónica de la base de datos autónoma y reglas de auditoría. |
