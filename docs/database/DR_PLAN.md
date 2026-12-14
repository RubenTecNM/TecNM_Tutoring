# Plan de Recuperación ante Desastres (DR) — Base de Datos Tutorías

> Alineado a **IFF-1026 (Tópicos de Base de Datos)** y **IFE-1014 (SLA 99%)** del Proyecto Integrador VII — TecNM Campus Monclova.

---

## 1. Objetivos de Recuperación (SLA / RTO / RPO)

| Métrica | Objetivo | Mecanismo que lo soporta |
| :--- | :--- | :--- |
| **Disponibilidad** | `99%` mensual | Contenedores con `restart: unless-stopped`, volumen persistente `tecnm_postgres_data`, healthcheck `pg_isready`. |
| **RPO (pérdida máxima de datos)** | `<= 24 h` (lógico diario) · `<= 15 min` (con WAL continuo) | Respaldo lógico diario (`backup_full`) + respaldo físico/incremental con WAL (`backup_incremental`). |
| **RTO (tiempo máximo de recuperación)** | `<= 30 min` (corrupción lógica) · `<= 60 min` (pérdida total) | Restauración automatizada vía `restore_backup` + `docker-compose up -d`. |

---

## 2. Clasificación de Incidentes de Base de Datos

| Severidad | Escenario | Estrategia de respuesta |
| :--- | :--- | :--- |
| **SEV-1 (Crítico)** | Pérdida total del contenedor/volumen `tecnm_postgres_data` o fallo de disco del host. | Reconstruir contenedor + restaurar último respaldo completo (`tecnm_tutoring`) o base física + WAL. |
| **SEV-2 (Alto)** | Corrupción lógica o borrado/modificación masiva errónea en una o más tablas. | Aislar acceso (`docker-compose stop backend`), inspeccionar `tutoring_audit_log`, restaurar en BD temporal y reinyectar filas afectadas o hacer switch completo. |
| **SEV-3 (Medio)** | Fallo de migración o inconsistencia puntual en un registro. | Consultar `old_data` / `changed_fields` en `tutoring_audit_log` y revertir transaccionalmente. |

---

## 3. Política de Respaldos Automatizados (Módulo `Backups` + `docs/database/scripts/`)

| Tipo | Mecanismo / Script | Frecuencia | Retención | Verificación |
| :--- | :--- | :--- | :--- | :--- |
| **Automático integrado (.NET 10)** | `backend/Modules/Backups/DailyBackupHostedService.cs` + `DatabaseBackupService.cs` (`pg_dump -Fc`) | Diario `23:59` (`America/Monterrey`) | Configurable (rotación automática) | `pg_restore --list` + registro en `tutoring_audit_log`. |
| **Manual desde UI / API (`Admin`)** | `AdminBackupsPanel.vue` → `GET /api/backups`, `POST /api/backups/run`, `GET /api/backups/{file}/download` | Bajo demanda por Coordinación | Misma política de retención | `pg_restore --list` + control de concurrencia (`409` si hay uno en curso). |
| **Completo lógico CLI (`pg_dump -Fc -Z 6`)** | `backup_full.sh` / `backup_full.ps1` | Diario / previo a despliegue | `7 días` (`RETENTION_DAYS`) | `pg_restore --list` automático sobre cada `.dump`. |
| **Físico base / Incremental PG 19 (`pg_basebackup`)** | `backup_incremental.sh` / `backup_incremental.ps1` | Base semanal (domingo) + incremental cada 6 h | `14 días` | `backup_manifest` con checksums `SHA256`. |

> **Nota PostgreSQL 19 (Incrementales nativos):** con `summarize_wal = on` y `wal_level = replica`, `backup_incremental` ejecuta `pg_basebackup --incremental=<manifest_previo>` (respaldo incremental por bloque nativo de PG 19). Sin `summarize_wal = on`, cae automáticamente a respaldo físico base con WAL embebido (`-X stream`).

---

## 4. Procedimientos Paso a Paso de Recuperación

### A. Corrupción lógica o borrado accidental (SEV-2 / SEV-3)
1. Detener escrituras: `docker-compose stop backend`.
2. Auditar el daño en `tutoring_audit_log`:
   ```sql
   SELECT id, table_name, record_id, action, actor, changed_at, changed_fields
   FROM tutoring_audit_log
   WHERE changed_at >= NOW() - INTERVAL '2 hours'
   ORDER BY changed_at DESC;
   ```
3. Si son pocos registros, reconstruir desde `old_data`. Si es masivo, restaurar el último `.dump` en BD temporal:
   ```powershell
   .\docs\database\scripts\restore_backup.ps1 -DumpFile .\backups\full\tecnm_tutoring_YYYYMMDD_HHMMSS.dump -TargetDb tecnm_tutoring_restore_test
   ```
4. Validar conteos y registros en `tecnm_tutoring_restore_test`; si se requiere reemplazo total, ejecutar `restore_backup` apuntando a `tecnm_tutoring` y reiniciar `backend`: `docker-compose start backend`.

### B. Pérdida total del contenedor o volumen `tecnm_postgres_data` (SEV-1)
1. Recrear infraestructura limpia:
   ```bash
   docker-compose down -v
   docker-compose up -d db
   ```
2. Esperar estado `healthy` en `tecnm-db` (`docker-compose ps`).
3. Restaurar último respaldo completo verificado de `tecnm_tutoring`:
   ```powershell
   .\docs\database\scripts\restore_backup.ps1 -DumpFile .\backups\full\tecnm_tutoring_YYYYMMDD_HHMMSS.dump -TargetDb tecnm_tutoring -Confirm
   ```
4. Levantar `backend` y `frontend`: `docker-compose up -d backend frontend`.
5. Validar `GET http://localhost:6100/api/health` (`HTTP 200`), login y conteos en `tecnm_tutoring`.

---

## 5. Captura de Actor en Bitácora de Auditoría (`tutoring_audit_log`)

`fn_audit_trigger()` resuelve el campo `actor` en este orden de prioridad sin modificar las transacciones de EF Core:
1. `current_setting('app.current_user', true)` (cuando se establece vía `SELECT set_config('app.current_user', '<email>', true);` en sesiones/transacciones explícitas).
2. Columnas de auditoría JWT de la propia fila (`deleted_by`, `updated_by`, `created_by`), inyectadas por los servicios `.NET 10` desde los claims del token activo.
3. `current_user` de PostgreSQL (operaciones administrativas directas en `psql`).

---

## 6. Pruebas Periódicas y Matriz de Responsabilidades

- **Simulacro mensual:** restaurar el último `.dump` en `tecnm_tutoring_restore_test`, validar integridad (`SELECT count(*)` en las 10 tablas + `tutoring_audit_log`), medir tiempo real contra RTO y eliminar la BD temporal al concluir.

| Rol | Responsabilidad |
| :--- | :--- |
| **Administrador de BD / Infraestructura** | Programar tareas cron/Task Scheduler de respaldos, monitorear espacio en disco, ejecutar restauración SEV-1/SEV-2 y simulacros mensuales. |
| **Líder Técnico Backend** | Verificar integridad de datos tras restauración, validar salud de API (`6090`) y autorizar reapertura del servicio. |
| **Coordinación de Tutorías** | Validar consistencia funcional de entregas, canalizaciones y métricas antes de declarar cerrado el incidente. |
