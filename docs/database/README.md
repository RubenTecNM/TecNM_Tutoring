# Base de Datos (`docs/database/`) — Estructura Organizada

> Índice técnico de scripts operativos, migraciones, automatización, diagramas y ejemplos de referencia (`tecnm_tutoring` + `tecnm_main`, PostgreSQL 19).

---

## Estructura de Carpetas

```text
docs/database/
├── README.md                              ← Este índice
├── DIAGRAMA_ER_TUTORIAS.md                ← Diagrama E-R vigente (11 tablas + tecnm_main + 19 triggers)
├── DEBIAN_DB_SETUP.md                     ← Guía de instalación en PostgreSQL nativo (Debian)
├── DR_PLAN.md                             ← Plan de Recuperación ante Desastres (RTO / RPO)
│
├── 02_tutoring.sql                        ← [PRODUCCIÓN] Esquema consolidado de Tutorías + auditoría + triggers
├── 20_single_tutor_group_per_period.sql   ← [PRODUCCIÓN] Migración idempotente (1 grupo activo por tutor/periodo)
├── 21_audit_log_triggers.sql              ← [PRODUCCIÓN] Migración idempotente (tutoring_audit_log + 10 triggers)
├── 22_external_identity_users.sql         ← [PRODUCCIÓN] Migración idempotente (users para TecNM_LoginControl)
│
├── 00_replication_hba.sh                  ← [DOCKER LOCAL] Habilita replicación streaming en pg_hba.conf
├── 01_users.sql                           ← [DOCKER LOCAL] Estructura limpia de tabla users (sin datos demo)
├── 03_main_legacy.sql                     ← [DOCKER LOCAL] Estructura limpia espejo tecnm_main (10 catálogos, sin datos demo)
│
├── migrations/                            ← Migraciones históricas incrementales (04..07, 09..19)
├── scripts/                               ← Automatización operativa (init host, backup completo/incremental, restore)
└── examples/                              ← Referencia legacy SET_MX (NO operativos / sin seeds demo)
```

---

## 1. Scripts Operativos de Producción (Raíz de `docs/database/`)

| Archivo | Propósito | Usado por |
| :--- | :--- | :--- |
| `02_tutoring.sql` | Esquema consolidado de las **9 tablas de Tutorías** + `tutoring_audit_log`, índices, `update_updated_at_column()`, `fn_audit_trigger()`, 9 triggers `BEFORE UPDATE` y 10 triggers `AFTER INSERT/UPDATE/DELETE`. **Sin datos demo.** | `scripts/init-host-db.sh` · `docker-compose.local-db.yml` |
| `22_external_identity_users.sql` | Crea/adapta `users` para identidad externa con `TecNM_LoginControl` (`external_id`, `password` nullable, `docente_clave`). **Sin usuarios demo.** | `scripts/init-host-db.sh` · `docker-compose.local-db.yml` |
| `21_audit_log_triggers.sql` | Migración idempotente de `tutoring_audit_log` + `fn_audit_trigger()` + 10 triggers de auditoría (también integrada al final de `02_tutoring.sql`). | `scripts/init-host-db.sh --apply-migrations` |
| `20_single_tutor_group_per_period.sql` | Migración idempotente para garantizar 1 grupo activo por tutor/periodo (también integrada en `02_tutoring.sql`). | `scripts/init-host-db.sh --apply-migrations` |

---

## 2. Scripts Exclusivos de Desarrollo Local (`docker-compose.local-db.yml`)

> **No ejecutar en servidor de producción.** Solo se montan en `/docker-entrypoint-initdb.d/` al levantar el entorno local con `docker compose -f docker-compose.yml -f docker-compose.local-db.yml up -d`.

| Archivo | Propósito |
| :--- | :--- |
| `00_replication_hba.sh` | Configura regla `host replication` en `pg_hba.conf` del contenedor `tecnm-db` para `tecnm-db-replica`. |
| `01_users.sql` | Crea la estructura limpia de `users` compatible con `TecNM_LoginControl` (sin usuarios demo). En producción se usa `22_external_identity_users.sql`. |
| `03_main_legacy.sql` | Crea la estructura limpia de la BD espejo `tecnm_main` (10 tablas de catálogo, sin datos demo). En producción `MainConnection` apunta a la BD institucional real. |

---

## 3. Automatización Operativa (`docs/database/scripts/`)

| Archivo | Propósito |
| :--- | :--- |
| `scripts/init-host-db.sh` · `init-host-db.ps1` | Inicialización segura de `tecnm_tutoring` en PostgreSQL nativo del host (Escenario A/B, guardia anti-destrucción, `schema_migrations`, `--verify-triggers`, `--check-docker-net`). Nunca toca BDs internas ni `pg_hba.conf`. |
| `scripts/backup_full.sh` · `backup_full.ps1` | Respaldo lógico completo (`pg_dump -Fc -Z 6`) de `tecnm_tutoring` y `tecnm_main`, validación con `pg_restore --list` y rotación (`RETENTION_DAYS`, default 7). |
| `scripts/backup_incremental.sh` · `backup_incremental.ps1` | Respaldo físico base/incremental PG 19 (`pg_basebackup -Ft -z -X stream` + `--incremental` cuando `summarize_wal=on`). |
| `scripts/restore_backup.sh` · `restore_backup.ps1` | Restauración controlada de archivos `.dump` con verificación previa y confirmación explícita. |

---

## 4. Migraciones Históricas (`docs/database/migrations/`)

Contiene las 15 migraciones incrementales previas (`04_plan_trabajo_capture.sql` a `07_monthly_follow_up_assignment.sql` y `09_final_follow_up_assignment.sql` a `19_referrals_area_catalog.sql`). **Todas ya están consolidadas dentro de `02_tutoring.sql`** y se conservan únicamente como historial de evolución del esquema para volúmenes muy antiguos.

---

## 5. Referencia Legacy (`docs/database/examples/`)

> **Carpeta aislada de material NO operativo.** Ningún archivo aquí se monta en Docker ni se ejecuta en producción. No contiene seeds ni datos demo.

| Archivo | Tipo | Descripción |
| :--- | :--- | :--- |
| `examples/scriptAlumnosTEC.sql` | Referencia SQL Server (`SET_MX`) | Dump original legado del sistema escolar (85 tablas). No ejecutable en PostgreSQL. |
| `examples/estructura_tablas.sql` | Referencia SQL Server (`SET_MX`) | Extracto simplificado de las 85 tablas legadas. |
| `examples/estructura_usuarios_alumnos.sql` | Referencia SQL Server (`SET_MX`) | Extracto de catálogos de usuarios/alumnos legados. |
| `examples/DIAGRAMA_ER_COMPLETO.md` | Diagrama legacy | Diagrama Mermaid de las 85 tablas legadas (`SET_MX`). |
| `examples/ESQUEMA_TABLAS.md` | Diccionario legacy | Documentación de las 85 tablas legadas (`SET_MX`). |
| `examples/esquema_tablas.html` | Visor HTML legacy | Visor interactivo del esquema legado (`SET_MX`). |
| `examples/base_de_datos_completa.canvas` | Obsidian Canvas legacy | Lienzo visual de las 85 tablas legadas (`SET_MX`). |
| `examples/esquema.canvas` | Obsidian Canvas legacy | Copia de referencia de `base_de_datos_completa.canvas`. |

---

## 6. Documentación y Diagramas Vigentes

| Archivo | Contenido |
| :--- | :--- |
| [`DIAGRAMA_ER_TUTORIAS.md`](./DIAGRAMA_ER_TUTORIAS.md) | **Diagrama E-R oficial vigente** (`tecnm_tutoring` + `tecnm_main` + 19 triggers + arquitectura de conexiones). |
| [`DEBIAN_DB_SETUP.md`](./DEBIAN_DB_SETUP.md) | Guía de instalación en servidor Debian con PostgreSQL nativo y despliegue con `scripts/deploy-server.sh`. |
| [`DR_PLAN.md`](./DR_PLAN.md) | Plan de Recuperación ante Desastres (RTO, RPO, incidentes SEV-1/2/3, pasos de recuperación y matriz de roles). |
| [`../specs/especificaciones_de_base_de_datos.md`](../specs/especificaciones_de_base_de_datos.md) | Especificación arquitectónica del Bounded Context Dual y reglas de auditoría. |
