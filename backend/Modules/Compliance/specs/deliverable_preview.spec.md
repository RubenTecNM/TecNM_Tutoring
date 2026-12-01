# Vista previa de Cumplimiento

`GET /api/compliance/tasks/{id}/preview` devuelve un PDF en línea a partir de la última captura guardada de cualquiera de los siete formatos. Admin y el tutor propietario tienen el mismo acceso que al detalle. El cliente puede enviar `tabKey` para mostrar una sola hoja válida de los libros mensual y final. Una clave inválida devuelve 400. Sin hoja seleccionada se muestran las hojas oficiales.

El servidor rellena la plantilla editable antes de convertir a PDF. El conversor se ejecuta en Docker con un perfil temporal por solicitud, un límite de tiempo y dos conversiones simultáneas como máximo. El frontend conserva las descargas editables y presenta los errores de vista previa de los registros reales.

Diagnóstico Inicial y Seguimiento Final usan sus plantillas XLSX oficiales. El libro Final conserva capturas sin celda equivalente en una hoja adicional que se incluye en la descarga editable.

Las pestañas abiertas con el cliente anterior pueden enviar `format=pdf` o `format=xlsx`. La API devuelve el contrato JSON anterior con una URL al PDF autenticado. Para el diagnóstico, la clave anterior `informe_del_diagnostico` se acepta en esa petición. Sin `format`, la respuesta sigue siendo el PDF en línea.
