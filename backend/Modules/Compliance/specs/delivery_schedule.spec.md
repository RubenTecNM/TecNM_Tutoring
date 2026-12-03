# Calendario de entregas

- `GET /api/compliance/schedule/{periodoId}` para Admin y User. Usa el periodo institucional de BD Principal. Devuelve los documentos, su mes fijo y su fecha límite asignada. User recibe los informes 1 a 4. Admin recibe además el informe 5.
- Ene/Feb–Jun tiene informes en febrero, marzo, abril, mayo y junio. Jul/Ago–Dic tiene informes en septiembre, octubre, noviembre, diciembre y enero siguiente. El año y el semestre provienen de la etiqueta institucional. Los periodos con etiqueta no reconocida producen 422.
- `PUT /api/compliance/schedule/{periodoId}` solo Admin. Recibe `{ version, items: [{ entregaNumero, itemKey, assignedDueDay }] }`. Acepta cambios parciales. `null` quita el día. Valida el documento contra el catálogo y el día contra el mes fijo. Un cambio con versión anterior devuelve 409. Repetir un estado ya guardado devuelve 200.
- Se guarda una configuración por periodo en `tutoring_delivery_schedules`. El calendario no crea tareas ni modifica fechas históricas de entrega.
- Cada documento devuelve su `formatKey`. El formulario muestra las fechas correspondientes a su formato y mes dentro de los cuatro informes de tutor.

## Secuencia de informes

- User consulta `GET /api/compliance/progress/{periodoId}` para su docente. Devuelve los informes 1 a 4 con sus formatos obligatorios pendientes, el estado de asignación y el primer informe que bloquea cada uno.
- El informe N queda bloqueado mientras algún formato obligatorio de un informe anterior no esté enviado (estado `OnTime` o `Late`). Un formato sin asignar se muestra como pendiente de asignación. El Anexo 15 no es requisito de avance. Admin conserva acceso a la asignación, consulta y revisión.
- Los documentos que pertenecen al mismo libro mensual o final cuentan como una sola entrega. Los formatos recurrentes se identifican por su mes oficial. Plan, Diagnóstico y libro Final se vinculan al informe institucional aunque una asignación anterior tenga otro mes. Las tareas recurrentes fuera del calendario y los periodos sin calendario conservan su flujo anterior.
- El detalle para User expone `blockingReport` si la tarea pendiente está bloqueada. El `PUT` de una tarea bloqueada devuelve 409 antes de guardar borrador o envío. Una tarea ya enviada sigue disponible para consulta y para reintentos idénticos.

## Puntualidad de la entrega

- Al aceptar el primer envío, se compara la fecha de recepción en Monclova (`America/Monterrey`) con la fecha límite del calendario. El día límite completo cuenta como a tiempo. Un envío posterior se registra como `Late` con la diferencia de días calendario.
- Para un formato individual se usa su propia fecha. Para el libro mensual o final se usa la última fecha configurada de sus documentos obligatorios, excluido el informe exclusivo de coordinación. Se aplica la misma relación formato–informe que usa la secuencia.
- Si no hay fecha aplicable, se acepta el envío con `OnTime` y cero días de retraso, como en las asignaciones anteriores al calendario. Los borradores no se clasifican.
- Se conservan `status` y `delay_days` del primer envío. Las modificaciones al calendario y los reintentos idénticos no recalculan una entrega ya guardada. El listado y los resúmenes leen esos campos.

## Tareas agrupadas del docente

- `GET /api/compliance/deliveries/{periodoId}` para User. Solo consulta tareas del docente de la sesión. Devuelve los informes 1 a 4 con sus tareas y avance de secuencia. Agrupa formatos con la misma regla de la secuencia y conserva tareas antiguas sin informe en un bloque separado.
- Filtros opcionales `entregaNumero` (1 a 4), `month`, `formatKey` y `status`. Se filtran las tareas visibles sin alterar los requisitos de avance. Un periodo sin calendario puede mostrar sus tareas sin informe cuando no se pide un informe específico.
- Las vistas previas, exportaciones y formularios mantienen sus rutas. Los endpoints de listado y resúmenes existentes conservan su contrato.

## Hojas programadas de un libro
- El catálogo guarda la clave de hoja de cada documento mensual o final. El calendario devuelve `tabKey` para esos documentos.
- Los listados de tareas y el resumen por formato incluyen `scheduledTabs` con título y clave, en orden del informe. Cada libro conserva una sola tarea y estado de entrega. Un libro fuera del calendario no recibe una hoja programada.
