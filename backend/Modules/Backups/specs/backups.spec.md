# Spec Backend — Módulo `Backups` (`api/backups`)

> Respaldos lógicos automatizados y manuales de `tecnm_tutoring` en PostgreSQL 19 (`pg_dump -Fc` + verificación `pg_restore --list`), con control de concurrencia y auditoría en `tutoring_audit_log`.

## 1. Componentes

| Archivo | Rol |
| :--- | :--- |
| `BackupsController.cs` | Endpoints HTTP protegidos con `[Authorize(Roles = "Admin")]`. |
| `DatabaseBackupService.cs` | Ejecuta `pg_dump -Fc`, verifica integridad con `pg_restore --list`, aplica rotación por días de retención y audita eventos en `tutoring_audit_log`. |
| `DailyBackupHostedService.cs` | `BackgroundService` que dispara respaldo automático diario a las **23:59** (zona horaria `America/Monterrey`) con prevención de doble disparo y reintento en caso de error. |
| `BackupsDTOs.cs` | `BackupItem`, `BackupOverview`, `BackupRunResult`. |

## 2. Endpoints (`api/backups`)

| Método y ruta | Rol | Respuesta |
| :--- | :---: | :--- |
| `GET /api/backups` | `Admin` | `200 BackupOverview`: horario programado, zona horaria, próxima ejecución, días de retención, estado `isRunning`, último respaldo exitoso y listado de archivos `.dump`. |
| `POST /api/backups/run` | `Admin` | `200 BackupRunResult` (genera respaldo `Manual` verificado y rota archivos vencidos); `409 Conflict` si ya hay un respaldo en curso. |
| `GET /api/backups/{fileName}/download` | `Admin` | `200 application/octet-stream` con el `.dump` solicitado (valida nombre seguro sin path traversal); `404` si no existe. |

## 3. Interfaz de Administración
- Consumido por `frontend/src/modules/tutor-roster/api/backupsApi.ts` y renderizado en `AdminBackupsPanel.vue` dentro de `/roster` (solo visible para `Admin`).
