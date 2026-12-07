using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Metrics;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/metrics/workbooks")]
public sealed class CoordinatorMatrixController(CoordinatorMatrixService service) : ControllerBase
{
    [HttpGet("MatrizControlCoordinacion")]
    public async Task<IActionResult> Get([FromQuery] int periodoId, CancellationToken cancellationToken)
    {
        var workbook = await service.GetWorkbookAsync(periodoId, cancellationToken);
        return workbook is null ? BadRequest(new { message = "El periodo escolar solicitado no está disponible." }) : Ok(workbook);
    }

    [HttpPut("matrix-{periodId:int}/tabs")]
    public async Task<IActionResult> SaveTab(int periodId, SaveCoordinatorWorkbookTab request, CancellationToken cancellationToken)
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.SaveTabAsync(periodId, request, email, ip, cancellationToken);
        return result.Outcome switch
        {
            MatrixSaveOutcome.Saved => Ok(result.Workbook),
            MatrixSaveOutcome.Conflict => Conflict(new
            {
                code = "CONFLICT",
                message = result.Message ?? "Otra sesión guardó esta pestaña. Copia tus cambios y vuelve a abrir la matriz para consultar la versión actual."
            }),
            _ => BadRequest(new { message = "Revisa el periodo y los datos de la pestaña." })
        };
    }
}
