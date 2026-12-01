# Seguimiento Final

Admin asigna `SeguimientoFinal` mediante `POST /api/compliance/assignments`. La BD usa `Anexo19Final` y admite un libro activo por docente y periodo. Repetir la petición con el mes original devuelve el mismo ID. Otro mes devuelve 409.

El tutor propietario consulta y guarda las cuatro hojas por `tabKey`. Se conservan las demás hojas y aplican las mismas reglas de permisos, auditoría y concurrencia del Seguimiento Mensual. Admin revisa el libro enviado con el endpoint existente.

- Anexo 19. Conteos enteros no negativos.
- Informe final. Conteos enteros no negativos. Desertores y la suma de aprobados y reprobados deben caber en el total indicado. Las causas por materia admiten un conteo no negativo.
- Resultados de reprobación. Cada fila contiene ocho porcentajes opcionales entre 0 y 100.
- Características del grupo. Captura de texto.

La entrega requiere las cuatro hojas guardadas, incluyendo la actual, y firma confirmada en esa hoja. Se conserva la primera entrega. El libro entregado queda en solo lectura.
