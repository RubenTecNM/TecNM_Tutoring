# Anexos 14, 15 y 19A independientes

Las plantillas Word independientes tienen campos y unidades de captura propios. Sus datos se guardan por separado de las hojas del Seguimiento Mensual. Admin asigna mediante `POST /api/compliance/assignments` con `Anexo14`, `Anexo15` o `Anexo19AMensual`. Hay una asignación activa por formato, docente, periodo y mes.

Detalle, guardado, entrega y revisión reutilizan los endpoints de entregables. Se mantienen permisos, auditoría e idempotencia. Las validaciones de cada pantalla aplican también en el servidor: sesiones e incidencias por asignatura en Anexo 14, ocho calificaciones opcionales por asignatura en Anexo 15 y conteos de atención y canalización en Anexo 19A. Los anexos 14 y 19A requieren firma al entregar.

## Exportación del libro mensual

`GET /api/compliance/tasks/{id}/export` devuelve el libro mensual XLSX con las seis hojas oficiales. Acceso igual al detalle. La exportación usa los datos guardados aunque el libro siga pendiente. Conserva las capas de estilo, fórmulas y combinaciones de la plantilla. Los campos que no tienen destino equivalente en el formato oficial se conservan en una hoja adicional de capturas. Si faltan espacios en la plantilla, las filas sobrantes también se incluyen en la hoja adicional. Las imágenes de firma quedan en la captura de la aplicación.
