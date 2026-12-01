using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Metrics;

[ApiController]
[Authorize(Roles = "Admin,User")]
[Route("api/metrics/unit-failure-tracking")]
public sealed class UnitFailureTrackingController(UnitFailureTrackingService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Read([FromQuery] int periodoId, CancellationToken cancellationToken)
    {
        var teacher = User.IsInRole("Admin") ? null : TeacherKey;
        if (!User.IsInRole("Admin") && string.IsNullOrWhiteSpace(teacher))
            return Forbid();
        if (periodoId < 1)
            return BadRequest(new { message = "Selecciona un periodo válido." });

        return Ok(await service.ReadAsync(periodoId, teacher, cancellationToken));
    }

    [HttpPut]
    [Authorize(Roles = "User")]
    public async Task<IActionResult> Save(SaveUnitFailureTrackingRequest request, CancellationToken cancellationToken)
    {
        var teacher = TeacherKey;
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(teacher) || string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.SaveAsync(request, teacher, email, ip, cancellationToken);
        return result.Outcome switch
        {
            UnitFailureSaveOutcome.Saved => Ok(result.Tracking),
            UnitFailureSaveOutcome.Conflict => Conflict(new { message = result.Message }),
            _ => UnprocessableEntity(new { message = result.Message })
        };
    }

    private string? TeacherKey => User.FindFirst("docente_clave")?.Value;
}
