# Cumplimiento por formato

- Admin consulta `GET /api/compliance/formats/overview?periodoId=&entregaNumero=` para obtener los formatos del informe y sus conteos de docentes a tiempo, con retraso, pendientes y sin asignación.
- Admin consulta `GET /api/compliance/formats/{formatKey}/tutors?periodoId=&entregaNumero=` para obtener los docentes y, cuando existe, la tarea con estado, días de retraso y fecha de revisión. Un docente sin asignación devuelve `task: null`.
- Los dos endpoints usan el mismo padrón de docentes activos que el resumen de Cumplimiento. Solo incluyen tareas activas del periodo. Los formatos recurrentes se filtran por el mes del informe. Plan, Diagnóstico y Final se identifican por periodo, como en la secuencia. Un libro se cuenta una vez aunque varias hojas aparezcan en el calendario.
- Los informes 1 a 4 incluyen el Anexo 15 donde aplica como opcional. El quinto informe es exclusivo de coordinación y no se cuenta como entrega de docentes. Una combinación de periodo, informe y formato sin calendario aplicable devuelve 422.
- Las acciones de formulario, vista previa, exportación y revisión conservan sus endpoints existentes.
