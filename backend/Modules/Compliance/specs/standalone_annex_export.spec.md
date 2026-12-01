# Exportación Word de anexos independientes

`GET /api/compliance/tasks/{id}/export` devuelve un DOCX editable de Anexo 14, Anexo 15 o Anexo 19A a partir de su plantilla oficial. Acceso para Admin y el tutor propietario. Se usa la última captura guardada, incluso si es borrador.

- Anexo 14. Encabezado, seis asignaturas, estudiantes, marcas de incidencias en sus columnas, sesiones, observaciones, fecha y nombres de firma.
- Anexo 15. Semestre, estudiante, número de control si existe, calificaciones por tema y observaciones. Los campos vacíos conservan sus celdas.
- Anexo 19A. Encabezado, estudiantes, conteos, áreas de canalización, observaciones, fecha y nombres de firma.
- Anexos 14 y 19A incluyen la confirmación de firma y su imagen PNG o JPEG válida cuando corresponde. WebP nuevo se convierte desde la pantalla. Se conserva el diseño y se repite una fila de la plantilla si la captura supera su capacidad.
