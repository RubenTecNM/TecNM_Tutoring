# Catálogo de periodos escolares

- `GET /api/academic-periods` admite los roles `Admin` y `User`. Lee `periodos` de la base principal sin modificarla.
- Devuelve un arreglo ordenado por inicio del calendario de reportes, del más reciente al más antiguo. Los periodos sin calendario van al final. Cada elemento contiene `id`, `label` y `reportMonths` (fechas ISO del primer día del mes).
- El catálogo conserva el ID de PostgreSQL, incluidos IDs previos como `1` e IDs anuales como `20262`. Cumplimiento y el catálogo comparten la interpretación del calendario. Un periodo reconocido por su nombre usa ese calendario. Si el nombre no incluye el semestre y año, un ID en formato `YYYYT` aporta esos datos.
- Cumplimiento, Métricas y Canalizaciones seleccionan periodos del catálogo y conservan el periodo `1` como opción inicial cuando existe. Si falta, seleccionan el más reciente del catálogo. Con el catálogo vacío o inaccesible, la pantalla informa el problema y no solicita datos de un periodo supuesto.
- Cumplimiento y Métricas muestran los meses de los cuatro informes de tutoría y del cierre según el mismo calendario. Al cambiar de periodo se limpia el mes. Los libros de Coordinación aceptan el ID seleccionado y muestran un aviso si el ID de la URL no existe.
