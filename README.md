# TecNM Campus Monclova — Sistema de Gestión de Tutorías (`TecNM_Tutoring`)

Aplicación institucional del **TecNM Campus Monclova** para gestionar, verificar, firmar y respaldar el ciclo completo de tutorías: **Cumplimiento de entregables y anexos**, **Asignación y listas de tutores/alumnos**, **Canalizaciones a áreas de apoyo**, **Métricas e índices de reprobación** y **Respaldos automatizados de PostgreSQL**.

---

## 1. Stack Tecnológico y Arquitectura

| Capa | Tecnología | Detalle |
| :--- | :--- | :--- |
| **Frontend (SPA)** | Vue 3 · TypeScript · Vite 7 · Vue Router · Axios | Servido por **Nginx** (`:6100 -> :80`), proxy a `/api/`, `/auth/remote-login` y `/swagger/`. |
| **Backend (API REST)** | .NET 10 · ASP.NET Core · EF Core 10 · Npgsql 10 · Swashbuckle · LibreOffice headless | Base de datos única autónoma vía `TecNMDbContext`; exportación oficial `.docx`/`.xlsx` y vista previa PDF. |
| **Base de Datos** | **PostgreSQL 19** (`tecnm_tutoring`) | 100% autónoma (18 tablas de dominio + `schema_migrations`, 33 triggers activos). |
| **Autenticación / SSO** | `TecNM_LoginControl` + JWT HMAC-SHA256 | Flujo SSO de 2 pasos (`ticket -> cookie module_state -> code -> canje backend-a-backend`) con cookies `HttpOnly` `auth_token`. |
| **Respaldos** | `backend/Modules/Backups/` + scripts CLI | Programador automático diario (`DailyBackupHostedService` a las 23:59 `America/Monterrey`), respaldo manual y descarga desde panel `Admin`. |

### Arquitectura de Módulos

```mermaid
flowchart TB
    LC[TecNM_LoginControl · SSO] -->|GET /auth/remote-login| NGINX[Nginx · Frontend Vue 3]
    USER[Navegador · Admin / Reviewer / User] --> NGINX
    NGINX -->|/api/* · /swagger/| API[Backend .NET 10 Web API]

    subgraph MODULES[Módulos Backend]
        AUTH[Auth · JWT + SSO]
        ROSTER[TutorRoster · Padrón + Firmas Digitales]
        COMP[Compliance · 5 Informes + Export .docx/.xlsx/PDF]
        REF[Referrals · Canalizaciones]
        MET[Metrics · Reprobación + Matriz + Semestral]
        BKP[Backups · Diario 23:59 + Manual Admin]
    end

    API --> MODULES
    MODULES -->|TecNMDbContext| PG[(PostgreSQL 19 · tecnm_tutoring)]
    COMP -->|Plantillas Oficiales| TPL[docs/formats/templates/]
    COMP -->|Vista previa PDF| LO[LibreOffice Headless]
    BKP -->|pg_dump -Fc + pg_restore --list| DUMPS[Respaldos Verificados .dump]
```

---

## 2. Roles, Flujo de Revisión/Firma y Reglas de Negocio

| Rol (`users.role`) | Alcance |
| :--- | :--- |
| **`Admin` (Coordinación)** | Visibilidad global. Autoriza/rechaza cuentas `Pending`, asigna grupos y entregas, configura calendario de 5 informes, carga su firma digital, firma/autoriza documentos verificados y ejecuta/descarga respaldos. |
| **`Reviewer` (Revisor/a Trabajo Social)** | Revisa entregables enviados por tutores y otorga **verificación ("luz verde")** con notas opcionales (`POST/PUT /api/compliance/tasks/{id}/verify`), **sin emitir firma**. |
| **`User` (Docente / Tutor)** | Gestiona su lista de alumnos (3 columnas de nombre + recursamiento + CSV), hasta 10 asignaturas, carga su firma digital en `/roster`, captura y entrega sus formatos/anexos, canalizaciones y métricas de su grupo. |
| **`Pending`** | Usuario nuevo autenticado por SSO en espera de autorización en `/pending-role` (sin acceso a endpoints de negocio). |

### Flujo de Verificación y Firma de Entregables

```mermaid
flowchart LR
    T[Tutor · User] -->|Captura + Firma digital /roster| S[Enviado · OnTime / Late<br/>Tolerancia 5 días naturales]
    S --> R[Revisor · Reviewer]
    R -->|POST /verify · Luz verde + notas sin firma| V[Verificado · verified_at]
    V --> A[Coordinación · Admin]
    A -->|POST /authorize-sign · Firma digital| F[Autorizado y Firmado<br/>coordinator_signed_at]
    F --> E[Exportación oficial .docx / .xlsx / PDF]
```

### Reglas Clave de Cumplimiento y Exportación
- **Sin bloqueo secuencial:** los tutores pueden capturar y entregar formatos de cualquier informe sin candado rígido entre entregas `N` y `N+1`.
- **Plazos y retraso unificado:** tolerancia de **5 días naturales** sobre la fecha límite asignada por Coordinación; el retraso se calcula y formatea de manera unificada (días, semanas y meses) en vista general, lista de tutores y detalle.
- **Formularios limpios:** sin arrastre indebido entre meses/informes, codificación UTF-8 limpia y campos base prellenados bloqueados (`readonly`/`disabled`).
- **Exportadores oficiales (`docs/formats/templates/`):**
  - **Plan de Trabajo** (`FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx`): 16 sesiones, paginación fiel y firma digital del tutor.
  - **Anexo 14** (`Anexo 14.docx` y `.xlsx`): N asignaturas (7 subcolumnas de incidencias `1..7`), N alumnos sin tope fijo, observaciones individuales/generales, bordes de firma en filas 44–45, `FitToWidth = 1` y títulos repetidos.
  - **Anexo 15** (`Anexo 15.docx` y `.xlsx`): llenado completo de datos/semestre/alumnos y soporte dinámico para más de 7 asignaturas.
  - **Anexo 19-A** (`Anexo 19-A.docx` y `.xlsx`): atención grupal/individual, canalizaciones, observaciones y firmas.
  - **Seguimiento Mensual** (`Anexos Seguimiento de Tutorías-MENSUAL-FJ-26.xlsx`): 6 hojas en orden oficial, *Lista de asistencia* con sesiones/fechas dinámicas y marcas `✓`/`✕` en fuente estándar, y *Seguimiento individual* con búsqueda de alumno, precarga cruzada y exportación por sesión/alumno (`Seguimiento individual - <Nombre o Matrícula>`).

---

## 3. Documentación y Especificaciones

- **Punto de entrada para agentes IA (SDD):** [AGENTS.md](./AGENTS.md)
- **Arquitectura:** [BACKEND_ARCHITECTURE.md](./docs/architecture/BACKEND_ARCHITECTURE.md) · [FRONTEND_ARCHITECTURE.md](./docs/architecture/FRONTEND_ARCHITECTURE.md) · [AUTH.md](./docs/architecture/AUTH.md)
- **Base de Datos y DR:** [docs/database/README.md](./docs/database/README.md) · [DIAGRAMA_ER_TUTORIAS.md](./docs/database/DIAGRAMA_ER_TUTORIAS.md) · [DEBIAN_DB_SETUP.md](./docs/database/DEBIAN_DB_SETUP.md) · [DR_PLAN.md](./docs/database/DR_PLAN.md)
- **Especificaciones técnicas:** [especificaciones_de_base_de_datos.md](./docs/specs/especificaciones_de_base_de_datos.md) · [specs/auth.spec.md](./specs/auth.spec.md) · [frontend/src/modules/compliance/specs/compliance.spec.md](./frontend/src/modules/compliance/specs/compliance.spec.md) · [backend/Modules/TutorRoster/specs/tutor_roster.spec.md](./backend/Modules/TutorRoster/specs/tutor_roster.spec.md)

---

## 4. Despliegue en Servidor (PostgreSQL 19 Nativo + Docker Compose)

Puertos parametrizables vía `.env` (nunca commitear `.env`):
- **Frontend (Nginx):** `${FRONTEND_PORT:-6100}:80`
- **Backend (.NET 10 API):** `${BACKEND_PORT:-6090}:6090`

```bash
# 1. Configurar .env (asistente interactivo seguro)
bash scripts/setup-env.sh --mode server

# 2. Inicializar/migrar BD en host y levantar backend + frontend
bash scripts/deploy-server.sh --verify-triggers

# 3. Actualizaciones posteriores en servidor
bash scripts/update-server.sh --verify-triggers

# 4. Verificación rápida de salud y sesión
bash scripts/deploy-server.sh --status
API_URL="http://127.0.0.1:${FRONTEND_PORT:-6100}" bash scripts/smoke-auth.sh
```
