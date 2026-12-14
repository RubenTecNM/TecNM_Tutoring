using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Compliance;

[ApiController]
[Authorize(Roles = "Admin,Reviewer,User")]
[Route("api/compliance/schedule/{periodId:int}")]
public sealed class DeliveryScheduleController(DeliveryScheduleService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DeliveryScheduleResponse>> Get(int periodId, CancellationToken cancellationToken)
    {
        var schedule = await service.GetAsync(periodId, User.IsInRole("Admin") || User.IsInRole("Reviewer"), cancellationToken);
        return schedule is null
            ? UnprocessableEntity(new { message = "El periodo no tiene un calendario institucional disponible." })
            : Ok(schedule);
    }

    [HttpGet("/api/compliance/progress/{periodId:int}")]
    [Authorize(Roles = "User")]
    public async Task<ActionResult<IReadOnlyList<DeliveryReportProgress>>> GetProgress(
        int periodId, CancellationToken cancellationToken)
    {
        var teacherKey = User.FindFirst("docente_clave")?.Value;
        if (string.IsNullOrWhiteSpace(teacherKey))
            return Forbid();

        var progress = await service.GetProgressAsync(periodId, teacherKey, cancellationToken);
        return progress is null
            ? UnprocessableEntity(new { message = "El periodo no tiene un calendario institucional disponible." })
            : Ok(progress);
    }

    [HttpGet("/api/compliance/deliveries/{periodId:int}")]
    [Authorize(Roles = "User")]
    public async Task<ActionResult<IReadOnlyList<TutorDeliveryGroup>>> GetDeliveries(
        int periodId, [FromQuery] TutorDeliveryQuery query, CancellationToken cancellationToken)
    {
        var teacherKey = User.FindFirst("docente_clave")?.Value;
        if (string.IsNullOrWhiteSpace(teacherKey))
            return Forbid();

        var groups = await service.GetTutorDeliveryGroupsAsync(periodId, teacherKey, query, cancellationToken);
        return groups is null
            ? UnprocessableEntity(new { message = "Los filtros de los informes no son válidos." })
            : Ok(groups);
    }

    [HttpPut]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<DeliveryScheduleResponse>> Save(
        int periodId, SaveDeliveryScheduleRequest request, CancellationToken cancellationToken)
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.SaveAsync(periodId, request, email, ip, cancellationToken);
        return result.Outcome switch
        {
            DeliveryScheduleOutcome.Saved => Ok(result.Schedule),
            DeliveryScheduleOutcome.Conflict => Conflict(new { message = "El calendario cambió. Recárgalo antes de guardar." }),
            _ => UnprocessableEntity(new { message = "Revisa el periodo, los documentos y los días de entrega." })
        };
    }
}
