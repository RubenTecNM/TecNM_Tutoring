using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Compliance;

[ApiController]
[Authorize(Roles = "Admin,Reviewer")]
[Route("api/compliance/formats")]
public sealed class FormatComplianceController(FormatComplianceService service) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<IReadOnlyList<FormatComplianceOverview>>> GetOverview(
        [FromQuery] int periodoId, [FromQuery] int entregaNumero, CancellationToken cancellationToken)
    {
        var result = await service.GetOverviewAsync(periodoId, entregaNumero, cancellationToken);
        return result is null
            ? UnprocessableEntity(new { message = "Selecciona un periodo y un informe de tutoría disponibles." })
            : Ok(result);
    }

    [HttpGet("{formatKey}/tutors")]
    public async Task<ActionResult<IReadOnlyList<FormatTutorEntry>>> GetTutors(
        string formatKey, [FromQuery] int periodoId, [FromQuery] int entregaNumero, CancellationToken cancellationToken)
    {
        var result = await service.GetTutorsAsync(periodoId, entregaNumero, formatKey, cancellationToken);
        return result is null
            ? UnprocessableEntity(new { message = "El formato no pertenece a ese informe del periodo." })
            : Ok(result);
    }
}
