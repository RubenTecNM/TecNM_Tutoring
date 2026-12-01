# Exportación Word del Plan de Trabajo

`GET /api/compliance/tasks/{id}/export` devuelve un archivo DOCX editable para Plan de Trabajo. Solo Admin y el docente propietario pueden descargarlo. Aplica también a borradores y utiliza la última captura guardada. Cuando la captura está vacía, mantiene la tabla oficial de 16 sesiones y deja sus campos sin capturar.

La plantilla conserva el membrete, las propiedades de tabla y el diseño de página. La exportación llena periodo, grupo, carrera, turno, objetivo, sesiones, notas mensuales y nombre del tutor. La confirmación de firma se refleja como texto. Si hay firma confirmada y una imagen PNG o JPEG válida, agrega la imagen. Para archivos WebP nuevos, la pantalla convierte a JPEG antes de guardar. Una imagen anterior que no se pueda incorporar deja un aviso en el documento.

La descarga conserva el nombre de archivo y el tipo MIME de Word. El libro mensual sigue usando la misma ruta con su formato XLSX.
