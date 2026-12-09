# Base de Datos (`docs/database/`) — Clasificación Operativa y de Pruebas

> Índice técnico de scripts, diagramas y separación entre esquema operativo y datos de prueba (`tecnm_tutoring` + `tecnm_main`, PostgreSQL 18).

---

## 1. Scripts Operativos Reales (Producción / Arranque)

| Archivo | Rol | Montado en `docker-compose.yml` |
| :--- | :--- | :--- |
| `02_tutoring.sql` | Esquema consolidado de las **9 tablas de Tutorías** + `tutoring_audit_log`, índices, `fn_audit_trigger()`, 9 triggers `BEFORE UPDATE` y 10 triggers `AFTER INSERT/UPDATE/DELETE`. **Sin datos demo.** | Sí (`/docker-entrypoint-initdb.d/`) |
| `04_plan_trabajo_capture.sql` .. `07_monthly_follow_up_assignment.sql` | Migraciones incrementales para volúmenes existentes (ya incluidas en `02_tutoring.sql`). | No (manual en upgrade) |
| `09_final_follow_up_assignment.sql` .. `20_single_tutor_group_per_period.sql` | Migraciones incrementales para volúmenes existentes (ya incluidas en `02_tutoring.sql`). | No (manual en upgrade) |
| `21_audit_log_triggers.sql` | Bitácora activa `tutoring_audit_log` + `fn_audit_trigger()` + triggers `AFTER INSERT/UPDATE/DELETE` (ya integrada al final de `02_tutoring.sql`). | No (manual en upgrade) |

---

## 1.1 Respaldos, Restauración y Continuidad (`scripts/` y `DR_PLAN.md`)

| Ruta | Propósito |
| :--- | :--- |
| `scripts/init-host-db.sh` | Inicialización segura de `tecnm_tutoring` en PostgreSQL nativo sobre Debian (Escenario A/B, guardia anti-destrucción, `schema_migrations`, `--verify-triggers`, `--check-docker-net`). |
| `DEBIAN_DB_SETUP.md` | Guía completa de instalación en servidor Debian: preparación DBA, funcionamiento de `init-host-db.sh`, verificación de triggers y despliegue con `scripts/deploy-server.sh`. |
| `scripts/backup_full.sh` · `scripts/backup_full.ps1` | Respaldo lógico completo (`pg_dump -Fc -Z 6`) de `tecnm_tutoring` y `tecnm_main` con verificación `pg_restore --list` y rotación (`RETENTION_DAYS`, default 7). |
| `scripts/backup_incremental.sh` · `scripts/backup_incremental.ps1` | Respaldo físico base/incremental PG 18 (`pg_basebackup -Ft -z -X stream` + `--incremental` cuando `summarize_wal=on`). |
| `scripts/restore_backup.sh` · `scripts/restore_backup.ps1` | Restauración controlada de `.dump` con validación previa y confirmación explícita. |
| `DR_PLAN.md` | Plan formal de Recuperación ante Desastres (RTO, RPO, clasificación SEV-1/2/3, procedimientos paso a paso y matriz de responsabilidades). |

---

## 2. Scripts Híbridos (Estructura + Seed Demo — Limpiar en Producción)

| Archivo | Parte operativa | Parte demo a excluir en producción |
| :--- | :--- | :--- |
| `01_users.sql` | Crea tabla `users` + columna `docente_clave`. *(Temporal hasta migrar a `TecNM_LoginControl`)* | `INSERT` de usuarios demo (`admin`, `usuario` con `TecNM-Demo-2026!`). |
| `03_main_legacy.sql` | Crea BD espejo `tecnm_main` (10 tablas de catálogo). | `INSERT` de seed demo al final (líneas 133–151: periodo `Ene-Jun 2026`, `D0001`, 2 alumnos). |

**Cómo aislar en producción:** ejecutar solo `02_tutoring.sql` en `tecnm_tutoring`, apuntar `ConnectionStrings__MainConnection` a la réplica real del sistema escolar (sin montar `03_main_legacy.sql`) y retirar `01_users.sql` al activar `TecNM_LoginControl`.

---

## 3. Scripts de Prueba / Seed / Referencia Legacy (NO Producción)

| Archivo | Tipo | Uso |
| :--- | :--- | :--- |
| `08_demo_monthly_workbook.sql` | **Seed demo puro** | Inserta 1 entregable ficticio `Asistencia` para `D0001` con 4 alumnos inventados. Excluir siempre en producción. |
| `scriptAlumnosTEC.sql` | Referencia SQL Server (`SET_MX`) | Dump original legado (85 tablas). No ejecutable en PostgreSQL. |
| `estructura_tablas.sql` | Referencia SQL Server (`SET_MX`) | Extracto simplificado de las 85 tablas legadas. |
| `estructura_usuarios_alumnos.sql` | Referencia SQL Server (`SET_MX`) | Extracto de catálogos de usuarios/alumnos legados. |

---

## 4. Diagramas y Documentación en `docs/database/`

| Archivo | Formato | Contenido | Coincide con PostgreSQL actual |
| :--- | :--- | :--- | :--- |
| `DIAGRAMA_ER_TUTORIAS.md` | Mermaid `erDiagram` + Arquitectura | **11 tablas reales de `tecnm_tutoring`** (incluye `tutoring_audit_log`), llaves lógicas hacia `tecnm_main`, triggers y réplica `db-replica`. | **Sí (fuente de verdad actual).** |
| `base_de_datos_completa.canvas` | Obsidian Canvas | 85 tablas del sistema escolar legado (`SET_MX`). | Solo referencia legacy (no incluye Tutorías). |
| `esquema.canvas` | Obsidian Canvas | **Duplicado exacto** (mismo SHA-256) de `base_de_datos_completa.canvas`. | Duplicado legacy. |
| `DIAGRAMA_ER_COMPLETO.md` | Mermaid `erDiagram` | 85 tablas legadas (`SET_MX`). | Solo referencia legacy. |
| `esquema_tablas.html` | HTML + Mermaid | Visor interactivo del esquema legado (`SET_MX`). | Solo referencia legacy. |
| `ESQUEMA_TABLAS.md` | Markdown | Diccionario de las 85 tablas legadas (`SET_MX`). | Solo referencia legacy. |
| `Proyecto Integrador VII.pdf` | PDF | Requerimientos académicos (IFF-1026 / IFH-1002). | Documento normativo (no es diagrama). |

> El ERD del dominio de Tutorías está en [`docs/specs/especificaciones_de_base_de_datos.md`](../specs/especificaciones_de_base_de_datos.md) (pendiente de actualizar de 3 a las 9 tablas actuales de Tutorías + arquitectura de réplica/auditoría/DR).
