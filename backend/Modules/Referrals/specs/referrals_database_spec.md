# Canalizaciones

`tutoring_referrals` conserva las llaves lógicas `matricula`, `periodo_id` y `tutor_clave`. Los nombres y la carrera se consultan en BD Principal. El espejo actual valida que el alumno esté inscrito y que exista el periodo. La pertenencia a un grupo del tutor requiere un padrón institucional por periodo.

## Catálogo y permisos

- Matrícula. Ocho dígitos o una letra y ocho dígitos, en mayúsculas.
- Origen. `Tutor` o `Docente`. Para Docente se requiere nombre de quien detectó el caso, seleccionado del catálogo o capturado manualmente.
- Áreas. Psychology, Nursing, Performance, Tutoring, SocialWork, Academic, Sports, MaintenanceScholarship, TransportScholarship, FoodScholarship.
- Motivos. Academic, Emotional, Personal, Discipline, Health, Socioeconomic.
- Estado. Sent, Received, Read, Unread, Attended, Unattended.
- User lista sus propios casos. Puede crear y editar o cancelar sus casos Sent y Unread. Admin lista y da seguimiento a todos los casos activos.
- Claves y correo del actor provienen del JWT. La ficha de alumno se resuelve en el servidor. Aplica la auditoría de diez campos y el borrado lógico.
- Hay una canalización activa por matrícula, área y periodo. Attended y borrado lógico liberan esa combinación. PostgreSQL garantiza la unicidad.
- La actualización de datos y estados usa concurrencia optimista con xmin. El historial anterior de estados se migra con InTracking a Read y Resolved a Attended. Maestro se migra a Docente.

## API

| Método | Ruta | Comportamiento |
| --- | --- | --- |
| GET | `/api/students/{matricula}` | Devuelve matrícula, nombre, carrera y semestre de un alumno inscrito o 404. |
| GET | `/api/teachers?q=` | Hasta ocho docentes activos con nombre y departamento. |
| GET | `/api/referrals` | Bandeja por alcance. Filtros opcionales periodoId, supportArea, referralReason, status y tutorClave. |
| GET | `/api/referrals/unread-count` | Admin consulta la cantidad de casos Sent y Unread. |
| POST | `/api/referrals` | User crea un caso Sent. requestId UUID deduplica reintentos del mismo tutor y devuelve el caso existente. Otra solicitud para una combinación activa devuelve 409. |
| PUT | `/api/referrals/{id}` | User actualiza un caso propio antes de que sea leído. |
| DELETE | `/api/referrals/{id}` | User cancela un caso propio modificable. Repetir la cancelación devuelve 204. |
| PATCH | `/api/referrals/{id}/status` | Admin actualiza estado y notas. expectedStatus opcional evita cambios desde una vista desactualizada. onlyIfNew solo marca Read cuando estaba Sent o Unread y conserva el estado si ya cambió. |

Los datos inválidos devuelven 422. Un caso fuera del alcance devuelve 404. Falta de rol o clave docente requerida devuelve 403.
