# Seguimiento Mensual

- Admin asigna `SeguimientoMensual` en `POST /api/compliance/assignments`. PostgreSQL usa `Asistencia` como tipo y admite un libro activo por docente, periodo y mes. Repetir la asignación devuelve el mismo ID.
- El detalle devuelve las seis hojas y `formPayload.tabs`. El tutor propietario guarda una hoja por petición con `tabKey`. El servidor valida la clave, la estructura y los datos de la hoja y conserva las demás.
- Se validan calificaciones 0–100, conteos enteros no negativos y reprobados que no excedan a inscritos. Un envío requiere las seis hojas guardadas, incluida la hoja actual, y la firma confirmada en la hoja desde la que se entrega. Datos inválidos devuelven 422.
- El envío bloquea la edición y conserva la puntualidad. Admin revisa con el mismo endpoint de los otros formatos. El docente consulta el resultado.
- Una escritura concurrente incompatible devuelve 409. Repetir un envío idéntico devuelve la entrega existente.
