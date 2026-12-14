using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.TutorRoster;

[ApiController]
[Authorize(Roles = "Admin,User")]
[Route("api/tutor-roster")]
public sealed class TutorRosterController(TutorRosterService service) : ControllerBase
{
    private const long MaxExcelBytes = 10 * 1024 * 1024;
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private string ActorEmail => User.FindFirst(JwtRegisteredClaimNames.Email)?.Value ?? "unknown@tecnm.mx";
    private string ActorIp => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "0.0.0.0";
    private string? TeacherKey => User.FindFirst("docente_clave")?.Value;

    // ── Coordinación (Admin) ─────────────────────────────────────────────────

    [Authorize(Roles = "Admin")]
    [HttpGet("tutors")]
    public async Task<IActionResult> ListTutors([FromQuery] int periodoId, CancellationToken cancellationToken) =>
        ToActionResult(await service.GetCoordinatorRosterAsync(periodoId, cancellationToken));

    [Authorize(Roles = "Admin")]
    [HttpPost("tutors/import")]
    [RequestSizeLimit(MaxExcelBytes)]
    public async Task<IActionResult> ImportTutors([FromQuery] int periodoId, IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Selecciona un archivo Excel (.xlsx) válido." });
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Solo se admiten archivos Excel en formato .xlsx." });

        await using var stream = file.OpenReadStream();
        return ToActionResult(await service.ImportTutorsExcelAsync(periodoId, stream, ActorEmail, ActorIp, cancellationToken));
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("tutors")]
    public async Task<IActionResult> UpsertTutor([FromBody] UpsertCoordinatorTutorRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await service.UpsertCoordinatorTutorAsync(request, ActorEmail, ActorIp, cancellationToken));

    [Authorize(Roles = "Admin")]
    [HttpPost("tutors/{assignmentId:guid}/release-group")]
    public async Task<IActionResult> ReleaseTutorGroup(Guid assignmentId, CancellationToken cancellationToken)
    {
        var result = await service.ReleaseCoordinatorTutorGroupAsync(assignmentId, ActorEmail, ActorIp, cancellationToken);
        return result.Status == RosterOperationStatus.Ok ? NoContent() : ToActionResult(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("tutors/{assignmentId:guid}")]
    public async Task<IActionResult> RemoveTutor(Guid assignmentId, CancellationToken cancellationToken)
    {
        var result = await service.RemoveCoordinatorTutorAsync(assignmentId, ActorEmail, ActorIp, cancellationToken);
        return result.Status == RosterOperationStatus.Ok ? NoContent() : ToActionResult(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("pending/{userId:guid}/authorize")]
    public async Task<IActionResult> AuthorizePendingUser(
        Guid userId, [FromQuery] int periodoId, [FromQuery] string? role, CancellationToken cancellationToken) =>
        ToActionResult(await service.AuthorizePendingUserAsync(userId, periodoId, role, ActorEmail, ActorIp, cancellationToken));

    [Authorize(Roles = "Admin")]
    [HttpPost("pending/{userId:guid}/reject")]
    public async Task<IActionResult> RejectPendingUser(
        Guid userId, [FromBody] RejectPendingUserRequest? request, CancellationToken cancellationToken) =>
        ToActionResult(await service.RejectPendingUserAsync(userId, request?.Reason, ActorEmail, ActorIp, cancellationToken));

    [Authorize(Roles = "Admin")]
    [HttpDelete("pending/{userId:guid}")]
    public async Task<IActionResult> RemovePendingUser(Guid userId, CancellationToken cancellationToken)
    {
        var result = await service.RejectPendingUserAsync(userId, null, ActorEmail, ActorIp, cancellationToken);
        return result.Status == RosterOperationStatus.Ok ? NoContent() : ToActionResult(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("periods/{periodId:int}/reset")]
    public async Task<IActionResult> ResetPeriod(int periodId, CancellationToken cancellationToken) =>
        ToActionResult(await service.ResetPeriodAssignmentsAsync(periodId, ActorEmail, ActorIp, cancellationToken));

    [Authorize(Roles = "Admin")]
    [HttpGet("templates/tutors")]
    public IActionResult DownloadTutorsTemplate()
    {
        var file = service.ReadTemplateFile(forTutors: true);
        return file is null
            ? NotFound(new { message = "La plantilla de asignación de tutores no está disponible." })
            : File(file.Value.Content, XlsxContentType, file.Value.FileName);
    }

    // ── Firma digital (Tutor y Coordinadora; Revisor no carga firma) ─────────

    [Authorize(Roles = "Admin,User")]
    [HttpGet("signature")]
    public async Task<IActionResult> GetOwnSignature(CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
            return Forbid();
        return ToActionResult(await service.GetUserSignatureAsync(userId, cancellationToken));
    }

    [Authorize(Roles = "Admin,User")]
    [HttpPut("signature")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> UploadOwnSignature(IFormFile? file, CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
            return Forbid();
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Selecciona una imagen de firma válida (PNG, JPG o WEBP)." });

        await using var stream = file.OpenReadStream();
        return ToActionResult(await service.SaveUserSignatureAsync(
            userId, stream, file.ContentType, ActorEmail, ActorIp, cancellationToken));
    }

    [Authorize(Roles = "Admin,User")]
    [HttpDelete("signature")]
    public async Task<IActionResult> DeleteOwnSignature(CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
            return Forbid();
        var result = await service.DeleteUserSignatureAsync(userId, ActorEmail, ActorIp, cancellationToken);
        return result.Status == RosterOperationStatus.Ok ? NoContent() : ToActionResult(result);
    }

    // ── Tutor (User) ─────────────────────────────────────────────────────────

    [Authorize(Roles = "User")]
    [HttpGet("students")]
    public async Task<IActionResult> GetOwnStudents([FromQuery] int periodoId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TeacherKey))
            return Forbid();
        return ToActionResult(await service.GetTutorOwnRosterAsync(periodoId, TeacherKey, cancellationToken));
    }

    [Authorize(Roles = "User")]
    [HttpPut("students/group")]
    public async Task<IActionResult> UpdateOwnGroup([FromBody] UpdateTutorGroupRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TeacherKey))
            return Forbid();
        return ToActionResult(await service.UpdateTutorOwnGroupAsync(request, TeacherKey, ActorEmail, ActorIp, cancellationToken));
    }

    [Authorize(Roles = "User")]
    [HttpPost("students/import")]
    [RequestSizeLimit(MaxExcelBytes)]
    public async Task<IActionResult> ImportStudents([FromQuery] int periodoId, IFormFile? file, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TeacherKey))
            return Forbid();
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Selecciona un archivo Excel (.xlsx) válido." });
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Solo se admiten archivos Excel en formato .xlsx." });

        await using var stream = file.OpenReadStream();
        return ToActionResult(await service.ImportStudentsExcelAsync(periodoId, stream, TeacherKey, ActorEmail, ActorIp, cancellationToken));
    }

    [Authorize(Roles = "User")]
    [HttpPut("students")]
    public async Task<IActionResult> UpsertStudent([FromBody] UpsertGroupStudentRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TeacherKey))
            return Forbid();
        return ToActionResult(await service.UpsertGroupStudentAsync(request, TeacherKey, ActorEmail, ActorIp, cancellationToken));
    }

    [Authorize(Roles = "User")]
    [HttpDelete("students/{studentId:guid}")]
    public async Task<IActionResult> RemoveStudent(Guid studentId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TeacherKey))
            return Forbid();
        var result = await service.RemoveGroupStudentAsync(studentId, TeacherKey, ActorEmail, ActorIp, cancellationToken);
        return result.Status == RosterOperationStatus.Ok ? NoContent() : ToActionResult(result);
    }

    [Authorize(Roles = "User")]
    [HttpPut("subjects")]
    public async Task<IActionResult> UpsertSubject([FromBody] UpsertGroupSubjectRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TeacherKey))
            return Forbid();
        return ToActionResult(await service.UpsertGroupSubjectAsync(request, TeacherKey, ActorEmail, ActorIp, cancellationToken));
    }

    [Authorize(Roles = "User")]
    [HttpPost("subjects/copy")]
    public async Task<IActionResult> CopySubjects([FromBody] CopyGroupSubjectsRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TeacherKey))
            return Forbid();
        return ToActionResult(await service.CopyGroupSubjectsAsync(request, TeacherKey, ActorEmail, ActorIp, cancellationToken));
    }

    [Authorize(Roles = "User")]
    [HttpDelete("subjects/{subjectId:guid}")]
    public async Task<IActionResult> RemoveSubject(Guid subjectId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TeacherKey))
            return Forbid();
        var result = await service.RemoveGroupSubjectAsync(subjectId, TeacherKey, ActorEmail, ActorIp, cancellationToken);
        return result.Status == RosterOperationStatus.Ok ? NoContent() : ToActionResult(result);
    }

    [Authorize(Roles = "User")]
    [HttpGet("templates/students")]
    public IActionResult DownloadStudentsTemplate()
    {
        var file = service.ReadTemplateFile(forTutors: false);
        return file is null
            ? NotFound(new { message = "La plantilla de lista de alumnos no está disponible." })
            : File(file.Value.Content, XlsxContentType, file.Value.FileName);
    }

    private IActionResult ToActionResult<T>(RosterOperationResult<T> result) => result.Status switch
    {
        RosterOperationStatus.Ok => Ok(result.Data),
        RosterOperationStatus.BadRequest => BadRequest(new { message = result.Message }),
        RosterOperationStatus.Conflict => Conflict(new { message = result.Message }),
        RosterOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { message = result.Message }),
        RosterOperationStatus.NotFound => NotFound(new { message = result.Message }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };
}
