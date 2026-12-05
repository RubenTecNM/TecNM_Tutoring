# Gráficas de reprobación y canalizaciones

- `GET /api/metrics/analytics/reports?periodoId=&entregaNumero=&month=&riskLevel=&search=` para Admin global y User limitado a su clave docente. Aplica los filtros de reportes de reprobación existentes y excluye los registros borrados.
- Reprobación mensual agrupa por mes de evaluación. Calcula `sum(reprobados) / sum(inscritos) × 100` sobre las capturas filtradas, con un decimal. No presenta meses sin inscritos. La gráfica señala el umbral de alerta del 30%.
- Canalizaciones por área usa el mismo periodo, mes y alcance del docente. El mes se toma de `created_at` en hora local de Monclova. El porcentaje usa como base todas las canalizaciones activas del resultado. El riesgo y la búsqueda por materia o grupo aplican a reprobación.
- La consulta devuelve agregados, sin datos de alumnos. Los filtros inválidos devuelven 400. No hay tablas o migraciones adicionales.
- `monthlyReferrals` devuelve el conteo por mes local, los inscritos de referencia y el porcentaje de canalización con un decimal. Usa la misma selección de casos que el total y el desglose por área. La base son los inscritos registrados en las fuentes de reprobación del mismo periodo, mes y docente o alcance institucional. El riesgo y la búsqueda no afectan la base de canalizaciones. Los meses con base y cero casos devuelven 0 %. Sin base, el porcentaje es nulo y se conserva el conteo. Es una tasa de casos por cada 100 inscritos registrados, que puede superar 100 por reincidencias o cobertura parcial de inscritos.

- Al filtrar por informe, la tabla y las gráficas usan el mismo mes del calendario. En canalizaciones también se verifica el año local de ese informe, incluido enero del año siguiente para el quinto informe de otoño.

## Reprobación desde Seguimiento Mensual y Final

- La gráfica de reprobación y la comparación mensual usan capturas de Métricas y libros de Cumplimiento enviados a tiempo o con retraso. Se excluyen borradores y borrados. La tabla de capturas conserva su fuente de Métricas.
- Seguimiento Mensual aporta inscritos y reprobados por materia desde la hoja `seguimiento_ind_reprob`. Se prioriza la captura de Métricas cuando coinciden docente, mes, grupo y materia (clave interna, clave oficial o nombre inequívoco). Si falta el grupo o la identidad de la materia es ambigua, se evita sumar la fila a una captura de Métricas que podría corresponder al mismo grupo o materia.
- Seguimiento Final aporta los conteos del grupo desde `informe_final_tutores` si ese grupo no está representado por fuentes con conteos por materia en el mes. Si falta el grupo, se usa únicamente si no hay otras capturas del docente en ese año y mes. Los porcentajes por unidad sin conteos no se convierten en alumnos.
- Se aplican riesgo y búsqueda después de resolver coincidencias. Los puntos incluyen `sources` con las fuentes que contribuyen a los totales. Se conserva el alcance por clave docente del JWT en todas las fuentes.

## Canalizaciones desde Anexo 19-A y Seguimiento

- Canalizaciones por área, total y comparación mensual combinan con prioridad jerárquica por `(docente_clave, año, mes)` para evitar duplicar los mismos casos. El año de cada mes se toma del calendario del periodo, incluido enero del año siguiente para Ago–Dic. Los meses fuera de los informes usan el año de inicio; los periodos históricos sin calendario conservan la comparación por mes:
  1. `Referrals`: si el docente tiene registros activos en `tutoring_referrals` en el año y mes locales del calendario (`America/Monterrey`), se usan exclusivamente esos registros para ese docente y mes.
  2. `Anexo19AMensual` / `MonthlyFollowUp`: en meses donde el docente no tiene registros en `tutoring_referrals`, se incorporan conteos declarados en entregas enviadas (`OnTime` o `Late`) de `Anexo19AMensual` o, en su defecto, de la hoja `anexo_19a_mensual_tutor` de `SeguimientoMensual`.
  3. `FinalFollowUp`: si un docente carece de canalizaciones mensuales en el periodo en las fuentes anteriores, la hoja `anexo_19_reporte_semestral` de `SeguimientoFinal` enviada aporta respaldo en el mes del entregable final.
- `referralAreas` desglosa sobre el catálogo institucional de nueve categorías (`SP` Servicios Psicológicos, `SS` Servicio de Salud / Enfermería, `AA` Asesoría Académica, `APAA` Apoyo Académico / Tutorías, `AS` Asistencia / Trabajo Social, `AD` Actividades Deportivas, `BM` Beca Manutención, `BT` Beca Transporte, `BA` Beca Alimenticia), devolviendo `areaCode`, `areaLabel`, `count` y `percentage` ordenados por porcentaje y conteo descendentes cuando existen casos (`[]` si el total es cero).
- Se mantiene consistencia exacta entre `totalReferrals`, `referralAreas` y `monthlyReferrals`, respetando el filtro de informe/mes y el alcance por `docente_clave`.

- La reprobación de User se filtra por grupo activo cuando el periodo tiene padrón. Se excluyen las hojas de Seguimiento sin grupo identificable. Las canalizaciones directas y el avance de entregas conservan el alcance por docente y periodo, porque sus registros no identifican un grupo por periodo.
