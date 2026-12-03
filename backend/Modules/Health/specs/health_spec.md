# Health — Spec Backend

Contrato compartido: [`specs/health.spec.md`](../../../../specs/health.spec.md).

- `GET /api/health` y `GET /health` públicos (`[AllowAnonymous]`), devuelven `200 { status: "ok", timestampUtc }` desde `HealthService` sin consultar dependencias externas.
