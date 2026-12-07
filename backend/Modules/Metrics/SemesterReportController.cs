using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Metrics;

[ApiController]
[Authorize(Roles = "Admin,User")]
[Route("api/metrics")]
public sealed class SemesterReportController(SemesterReportService service) : ControllerBase
{
    [HttpGet("readiness")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetReadiness([FromQuery] int periodoId, CancellationToken cancellationToken)
    {
        var isAdmin = User.IsInRole("Admin");
        var teacherKey = isAdmin ? null : User.FindFirst("docente_clave")?.Value;
        if (!isAdmin && string.IsNullOrWhiteSpace(teacherKey))
            return Forbid();

        var readiness = await service.GetReadinessAsync(periodoId, cancellationToken, teacherKey);
        return readiness is null ? BadRequest(new { message = "El periodo no tiene un calendario institucional disponible." }) : Ok(readiness);
    }

    [HttpGet("workbooks/ReporteSemestralCoordinador")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetWorkbook([FromQuery] int periodoId, CancellationToken cancellationToken)
    {
        var workbook = await service.GetWorkbookAsync(periodoId, cancellationToken);
        return workbook is null ? BadRequest(new { message = "El periodo no tiene un calendario institucional disponible." }) : Ok(workbook);
    }

    [HttpPut("workbooks/semester-{periodId:int}/tabs")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SaveTab(int periodId, SaveCoordinatorWorkbookTab request, CancellationToken cancellationToken)
    {
        var actor = GetActor();
        if (actor is null)
            return Forbid();

        return Respond(await service.SaveTabAsync(periodId, request, actor.Value.Email, actor.Value.Ip, cancellationToken));
    }

    [HttpPost("final-report/finalize")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Finalize(FinalizeSemesterReport request, CancellationToken cancellationToken)
    {
        var actor = GetActor();
        if (actor is null)
            return Forbid();

        return Respond(await service.FinalizeAsync(request.PeriodoId, actor.Value.Email, actor.Value.Ip, cancellationToken));
    }

    private (string Email, string Ip)? GetActor()
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        return string.IsNullOrWhiteSpace(email) || ip is null ? null : (email, ip);
    }

    private IActionResult Respond(SemesterReportResult result) => result.Outcome switch
    {
        SemesterReportOutcome.Saved => Ok(result.Workbook),
        SemesterReportOutcome.ThresholdNotMet => Conflict(new
        {
            code = "THRESHOLD_NOT_MET",
            message = "El cierre requiere al menos 90% de entregas obligatorias enviadas.",
            readiness = result.Readiness
        }),
        SemesterReportOutcome.Conflict => Conflict(new { message = "El reporte se cerró o cambió. Recárgalo antes de continuar." }),
        _ => BadRequest(new { message = "Revisa el periodo y los datos de la hoja." })
    };
}
