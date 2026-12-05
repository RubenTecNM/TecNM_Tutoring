# Vista previa de Cumplimiento

`GET /api/compliance/tasks/{id}/preview` devuelve un PDF en línea a partir de la última captura guardada de cualquiera de los siete formatos. Admin y el tutor propietario tienen el mismo acceso que al detalle. El cliente puede enviar `tabKey` para mostrar una sola hoja válida de los libros mensual y final. Una clave inválida devuelve 400. Sin hoja seleccionada se muestran las hojas oficiales.

El servidor rellena la plantilla editable antes de convertir a PDF. El conversor se ejecuta en Docker con un perfil temporal por solicitud, un límite de tiempo y dos conversiones simultáneas como máximo. El frontend conserva las descargas editables y presenta los errores de vista previa de los registros reales.

Diagnóstico Inicial y Seguimiento Final usan sus plantillas XLSX oficiales. El libro Final conserva capturas sin celda equivalente en una hoja adicional que se incluye en la descarga editable.

Las pestañas abiertas con el cliente anterior pueden enviar `format=pdf` o `format=xlsx`. La API devuelve el contrato JSON anterior con una URL al PDF autenticado. Para el diagnóstico, la clave anterior `informe_del_diagnostico` se acepta en esa petición. Sin `format`, la respuesta sigue siendo el PDF en línea.

## Vista tabular del libro

- `GET /api/compliance/tasks/{id}/preview/worksheets?tabKey=` devuelve las hojas visibles del mismo XLSX que genera Cumplimiento, con las celdas guardadas y sus coordenadas. Respeta el acceso de Admin y del docente propietario.
- Aplica a Diagnóstico Inicial y a Seguimiento Mensual y Final. Un formato Word devuelve 422 y una hoja ajena devuelve 400. Tanto la vista PDF como la exportación mantienen sus contratos.
- Se muestran hasta 200 filas y 64 columnas por hoja. La respuesta indica si hay celdas con contenido fuera de ese rango. Las fórmulas se muestran mediante su valor almacenado. El PDF sigue siendo la vista del diseño oficial.
La respuesta tabular incluye los rangos combinados que contienen texto dentro del área visible. Estos rangos se acotan al límite de la vista previa.
