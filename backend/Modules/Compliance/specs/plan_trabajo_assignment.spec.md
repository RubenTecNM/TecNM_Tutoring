# Asignación y revisión del Plan de Trabajo

- `POST /api/compliance/plans` (Admin) recibe `docenteClave`, `periodoId` y `reportingMonth` (1–12). Valida docente activo y periodo en BD Principal. Devuelve 201 con el plan pendiente o 200 con la asignación activa existente si coincide el mes. Otro mes para esa misma asignación devuelve 409.
- PostgreSQL garantiza un Plan de Trabajo activo por docente y periodo con un índice único parcial. Se registra correo e IP de la sesión al asignar.
- `PUT /api/compliance/tasks/{id}/review` (Admin) marca un Plan de Trabajo enviado como revisado y devuelve 200. Un reintento conserva la primera revisión. Plan pendiente devuelve 409. Plan ausente o eliminado devuelve 404.
- El detalle y el listado incluyen `reviewedAt`, nulo hasta la revisión. La revisión registra fecha, correo e IP sin cambiar puntualidad ni captura.
- En el detalle por docente, Admin elige el mes y asigna el plan. En el formulario Plan de Trabajo consulta la captura y marca la revisión. Ambos roles ven el estado de revisión.
