# Seguimiento por unidad

- `GET /api/metrics/unit-failure-tracking?periodoId=` devuelve el periodo, filas y promedio. User consulta su propia captura. Admin consulta todas las filas y los comentarios por docente. Admin tiene acceso de lectura.
- Cada docente tiene una captura activa por periodo con comentario y versión. Cada fila identifica una materia institucional y un grupo. Se aceptan claves internas u oficiales inequívocas. La clave del docente proviene del JWT y el nombre se resuelve en BD Principal.
- `PUT /api/metrics/unit-failure-tracking` recibe `periodoId`, `version`, `comments` y `rows[]`. Cada fila envía `claveMateria`, `grupo` y ocho `units` numéricos o nulos. Null indica unidad sin evaluar y cero cuenta en el promedio. Se admiten hasta dos decimales entre 0 y 100. Una unidad superior a 30% genera alerta visual.
- La captura contiene hasta 200 filas. No se aceptan materias y grupos repetidos. Los grupos ya guardados conservan su identidad y deben incluirse al guardar. Los comentarios admiten 4000 caracteres.
- El guardado es atómico con auditoría y exclusión de borrados lógicos. Un reintento idéntico conserva versión y fecha. Si cambió la captura desde la versión consultada, devuelve 409.
- El guardar valida periodo de BD Principal y docente activo. La identidad del grupo sigue siendo de captura manual hasta contar con el padrón docente–grupo por periodo.

- Con padrón configurado, User consulta y guarda solo filas de sus grupos activos del periodo. Las filas históricas de otros grupos se conservan en PostgreSQL y siguen visibles para Admin.
