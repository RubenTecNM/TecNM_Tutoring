# Captura de reprobación por materia y grupo

Contrato vigente para `/api/metrics/failures`. El reporte agregado usa `tutoring_failure_reports`.

- `POST` para User vinculado a docente activo. El docente proviene del JWT. El periodo y la materia se validan en BD Principal. Acepta `clave_materia` o una `clave_oficial` inequívoca. Persiste la clave de materia y devuelve el nombre institucional.
- El grupo se recorta y normaliza a mayúsculas (1–16 caracteres). Requiere mes 1–12, total positivo y reprobados entre cero y total. `failedUnits` admite 64 caracteres y `preventiveActions` 4000.
- Calcula reprobados / inscritos × 100 con dos decimales. Sobre el porcentaje publicado, riesgo Low por debajo de 15, Medium desde 15, High desde 30 y Critical desde 45. La intervención se activa por encima de 30.
- Una captura activa por docente, materia, grupo, periodo y mes. POST idéntico devuelve 200 con el mismo ID. Una captura nueva devuelve 201. Otra captura con la misma combinación y distinto contenido devuelve 409. PostgreSQL garantiza la unicidad frente a concurrencia.
- `GET` para Admin global y User limitado a su clave docente. Requiere `periodoId` positivo. Filtros opcionales `entregaNumero`, `month`, `riskLevel`, `search`. Busca claves interna y oficial, materia, grupo y docente sin distinguir mayúsculas ni acentos. Excluye borrados lógicos.
- Devuelve `{ data, page, limit, total, summary }`. Paginación de 1 a 100 filas, ordenado por creación descendente e ID. El resumen incluye intervenciones, críticos y promedio simple de porcentajes en el conjunto filtrado.
- Captura inválida devuelve 422. Filtros inválidos devuelven 400. Los reportes previos se pueden leer aunque falten datos del catálogo.

## Filtro por número de informe

- `entregaNumero` corresponde a la posición (1–5) en el calendario de reportes del periodo. Los informes 1–4 están disponibles para ambos roles. El quinto está reservado a Admin y devuelve 403 a User.
- La API deriva el mes del informe en el servidor y selecciona las capturas de ese mes en el periodo. Devuelve 400 si el informe está fuera de rango, el periodo carece de calendario o `month` contradice el mes del informe.
- Las consultas sin `entregaNumero` mantienen el filtro mensual existente. La captura conserva su contrato por periodo y mes.

- User consulta y captura reprobación solo en sus grupos activos del periodo cuando existe historial de padrón para ese periodo. Se ignoran espacios, guiones y marcas ordinales en las claves de grupo. Un periodo sin historial de padrón conserva el alcance por docente.
