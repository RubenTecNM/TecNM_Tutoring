# Diagnóstico Inicial

- Admin asigna mediante `POST /api/compliance/assignments` con `formatKey: DiagnosticoInicial`, `docenteClave`, `periodoId` y `reportingMonth`. Este endpoint también acepta `PlanTrabajo`. `POST /api/compliance/plans` conserva su contrato.
- Se admite un diagnóstico activo por docente y periodo. Se validan docente y periodo institucionales. Mismo mes devuelve la asignación existente. Otro mes devuelve 409.
- Detalle, guardado y revisión reutilizan `/api/compliance/tasks/{id}`, `/form` y `/review`. Aplican los permisos, la auditoría, la concurrencia y la respuesta `reviewedAt` del Plan de Trabajo. No admite pestañas.
- El borrador guarda conteos enteros no negativos. Desertores y la suma de aprobados y reprobados deben caber en el total recibido.
- El envío exige tutor, fecha ISO, grupo, turno, periodo y características del grupo. Si hay desertores exige sus motivos. Aprobados, reprobados y desertores en conjunto no pueden exceder el total recibido. Los datos inválidos devuelven 422.
- El primer envío queda `OnTime` mientras no exista una ventana configurada. Un envío repetido con el mismo contenido conserva la entrega.
