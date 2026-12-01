using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Referrals;

[ApiController]
[Authorize(Roles = "Admin,User")]
[Route("api/referrals")]
public sealed class ReferralsController(ReferralService service, ReferralDirectory directory) : ControllerBase
{
    [HttpGet("/api/students/{matricula}")]
    public async Task<IActionResult> GetStudent(string matricula, CancellationToken cancellationToken)
    {
        if (!CanRead())
            return Forbid();

        var student = await directory.FindStudentAsync(matricula, cancellationToken);
        return student is null ? NotFound(new { message = "No se encontró un alumno inscrito con esa matrícula." }) : Ok(student);
    }

    [HttpGet("/api/teachers")]
    public async Task<IActionResult> GetTeachers([FromQuery] string? q, CancellationToken cancellationToken)
    {
        if (!CanRead())
            return Forbid();
        if (q?.Length > 160)
            return BadRequest(new { message = "La búsqueda de docente es demasiado larga." });

        return Ok(await directory.SearchTeachersAsync(q, cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> GetReferrals([FromQuery] ReferralFilters filters, CancellationToken cancellationToken)
    {
        if (!CanRead())
            return Forbid();

        var records = await service.ListAsync(filters, User.IsInRole("Admin") ? null : TeacherKey, cancellationToken);
        return records is null ? UnprocessableEntity(new { message = "Los filtros de canalizaciones no son válidos." }) : Ok(records);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount(CancellationToken cancellationToken) =>
        Ok(new { count = await service.CountUnreadAsync(cancellationToken) });

    [Authorize(Roles = "User")]
    [HttpPost]
    public async Task<IActionResult> Create(ReferralRequest request, CancellationToken cancellationToken) =>
        GetActor() is { TeacherKey: { Length: > 0 } } actor
            ? Respond(await service.CreateAsync(request, actor, cancellationToken)) : Forbid();

    [Authorize(Roles = "User")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, ReferralRequest request, CancellationToken cancellationToken) =>
        GetActor() is { TeacherKey: { Length: > 0 } } actor
            ? Respond(await service.UpdateAsync(id, request, actor, cancellationToken)) : Forbid();

    [Authorize(Roles = "User")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken) =>
        GetActor() is { TeacherKey: { Length: > 0 } } actor
            ? Respond(await service.CancelAsync(id, actor, cancellationToken)) : Forbid();

    [Authorize(Roles = "Admin")]
    [HttpPatch("{id:guid}/status")]
    public async Task<IActionResult> UpdateStatus(Guid id, ReferralStatusRequest request, CancellationToken cancellationToken) =>
        GetActor() is { } actor
            ? Respond(await service.UpdateStatusAsync(id, request, actor, cancellationToken)) : Forbid();

    private string? TeacherKey => User.FindFirst("docente_clave")?.Value;

    private bool CanRead() => User.IsInRole("Admin") || !string.IsNullOrWhiteSpace(TeacherKey);

    private ReferralActor? GetActor()
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        return string.IsNullOrWhiteSpace(email) || ip is null ? null : new(email, ip, TeacherKey);
    }

    private IActionResult Respond(ReferralResult result) => result.Outcome switch
    {
        ReferralOutcome.Created => StatusCode(StatusCodes.Status201Created, result.Referral),
        ReferralOutcome.Saved when result.Referral is null => NoContent(),
        ReferralOutcome.Saved => Ok(result.Referral),
        ReferralOutcome.Invalid => UnprocessableEntity(new { message = result.Message }),
        ReferralOutcome.Conflict => Conflict(new { message = result.Message }),
        _ => NotFound(new { message = "No se encontró la canalización." })
    };
}
