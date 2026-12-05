using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Metrics;

[ApiController]
[Authorize(Roles = "Admin,User")]
[Route("api/metrics/failures")]
public sealed class MetricsController(FailureReportService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] FailureReportQuery query, CancellationToken cancellationToken)
    {
        var isAdmin = User.IsInRole("Admin");
        var teacherKey = isAdmin ? null : TeacherKey;
        if (!isAdmin && (string.IsNullOrWhiteSpace(teacherKey) || query.EntregaNumero == 5))
            return Forbid();

        var reports = await service.ListAsync(query, teacherKey, cancellationToken);
        return reports is null ? BadRequest(new { message = "Los filtros de reprobación no son válidos." }) : Ok(reports);
    }

    [HttpGet("/api/metrics/analytics/reports")]
    public async Task<IActionResult> GetAnalytics([FromQuery] FailureReportQuery query, CancellationToken cancellationToken)
    {
        var isAdmin = User.IsInRole("Admin");
        var teacherKey = isAdmin ? null : TeacherKey;
        if (!isAdmin && (string.IsNullOrWhiteSpace(teacherKey) || query.EntregaNumero == 5))
            return Forbid();

        var analytics = await service.GetAnalyticsAsync(query, teacherKey, cancellationToken);
        return analytics is null ? BadRequest(new { message = "Los filtros de las gráficas no son válidos." }) : Ok(analytics);
    }

    [Authorize(Roles = "User")]
    [HttpPost]
    public async Task<IActionResult> Create(CreateFailureReportRequest request, CancellationToken cancellationToken)
    {
        var teacherKey = TeacherKey;
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(teacherKey) || string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.CreateAsync(request, teacherKey, email, ip, cancellationToken);
        return result.Outcome switch
        {
            FailureReportOutcome.Created => StatusCode(StatusCodes.Status201Created, result.Report),
            FailureReportOutcome.Existing => Ok(result.Report),
            FailureReportOutcome.Conflict => Conflict(new { message = result.Message }),
            _ => UnprocessableEntity(new { message = result.Message })
        };
    }

    private string? TeacherKey => User.FindFirst("docente_clave")?.Value;
}
