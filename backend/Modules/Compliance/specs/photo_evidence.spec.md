# Evidencia fotográfica del Seguimiento Final

- La hoja `informe_final_tutores` del Seguimiento Final permite adjuntar fotos. El envío sin fotos conserva el flujo existente.
- `POST /api/compliance/tasks/{id}/form` acepta multipart con `tabKey`, `formPayload` (JSON), `submit` y uno o más `photoEvidenceFiles`. El `PUT` JSON sigue vigente para formularios sin archivos. Solo puede escribir el tutor propietario con captura abierta y habilitada por la secuencia.
- Se validan JPG, PNG y WEBP por tipo declarado y firma del archivo, 5 MiB por imagen y un máximo de 10 fotos distintas por tarea. Se rechaza con 413 el tamaño excesivo, 415 el tipo no admitido y 422 la cantidad o la hoja inválida.
- El contenido se guarda en PostgreSQL junto con el formulario en una sola transacción. Los reintentos con el mismo contenido no duplican archivos. Una entrega enviada admite solo reintentos idénticos.
- El detalle de tarea devuelve `photoEvidence` con identificador y nombre. `GET /api/compliance/tasks/{id}/evidence/{evidenceId}` entrega la imagen al tutor propietario o Admin, con caché privada deshabilitada. Los archivos se consultan desde el formulario.
