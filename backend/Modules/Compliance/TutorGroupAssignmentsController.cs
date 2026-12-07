using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Compliance;

[ApiController]
[Authorize(Roles = "Admin,User")]
[Route("api/compliance/group-assignments")]
public sealed class TutorGroupAssignmentsController(TutorGroupAssignmentService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<TutorGroupAssignmentListResponse>> List([FromQuery] int periodoId,
        CancellationToken cancellationToken)
    {
        var isAdmin = User.IsInRole("Admin");
        var teacherKey = User.FindFirst("docente_clave")?.Value;
        if (!isAdmin && string.IsNullOrWhiteSpace(teacherKey))
            return Forbid();

        var result = await service.ListAsync(periodoId, isAdmin ? null : teacherKey, isAdmin, cancellationToken);
        return result is null
            ? BadRequest(new { message = "Selecciona un periodo válido para consultar los grupos tutorados." })
            : Ok(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<ActionResult<TutorGroupAssignmentResponse>> Upsert(
        [FromBody] UpsertTutorGroupAssignmentRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
            return BadRequest(new { message = "La solicitud de asignación de grupo no es válida." });

        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.UpsertAsync(request, email, ip, cancellationToken);
        return result.Outcome switch
        {
            TutorGroupSaveOutcome.Created => StatusCode(StatusCodes.Status201Created, result.Assignment),
            TutorGroupSaveOutcome.Updated or TutorGroupSaveOutcome.Existing => Ok(result.Assignment),
            TutorGroupSaveOutcome.Conflict => Conflict(new { message = result.Message }),
            _ => UnprocessableEntity(new { message = result.Message })
        };
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var outcome = await service.DeleteAsync(id, email, ip, cancellationToken);
        return outcome == TutorGroupDeleteOutcome.NotFound ? NotFound() : NoContent();
    }
}
