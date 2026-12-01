using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Compliance;

[ApiController]
[Authorize(Roles = "Admin,User")]
[Route("api/compliance")]
public sealed class ComplianceController(ComplianceService service) : ControllerBase
{
    [Authorize(Roles = "Admin")]
    [HttpGet("summary")]
    public async Task<ActionResult<ComplianceSummaryPage>> GetSummary(
        [FromQuery] ComplianceSummaryQuery query, CancellationToken cancellationToken)
    {
        var result = await service.GetSummaryAsync(query, cancellationToken);
        return result is null
            ? BadRequest(new { message = "Los filtros de cumplimiento no son válidos." })
            : Ok(result);
    }

    [HttpGet("{docenteClave}/{periodoId:int}")]
    public async Task<ActionResult<DeliverableListPage>> GetDeliverables(
        string docenteClave, int periodoId, [FromQuery] ComplianceSummaryQuery query,
        CancellationToken cancellationToken)
    {
        var currentTeacher = User.FindFirst("docente_clave")?.Value;
        var teacherKey = docenteClave == "me" ? currentTeacher : docenteClave.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(teacherKey)
            || (!User.IsInRole("Admin") && teacherKey != currentTeacher))
        {
            return Forbid();
        }

        var result = await service.GetDeliverablesAsync(
            teacherKey, query with { PeriodoId = periodoId }, cancellationToken);
        return result is null
            ? BadRequest(new { message = "Los filtros de cumplimiento no son válidos." })
            : Ok(result);
    }

    [HttpGet("tasks/{id:guid}")]
    public async Task<ActionResult<DeliverableFormTask>> GetTask(Guid id, CancellationToken cancellationToken)
    {
        var teacherKey = User.FindFirst("docente_clave")?.Value;
        var isAdmin = User.IsInRole("Admin");
        if (!isAdmin && string.IsNullOrWhiteSpace(teacherKey))
            return Forbid();

        var result = await service.GetTaskAsync(id, isAdmin ? null : teacherKey, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("tasks/{id:guid}/export")]
    public async Task<IActionResult> ExportTask(Guid id, [FromServices] ComplianceDocumentExport exporter,
        CancellationToken cancellationToken)
    {
        var result = await GetTask(id, cancellationToken);
        if (result.Result is not OkObjectResult { Value: DeliverableFormTask task })
            return result.Result!;

        var document = await exporter.ExportAsync(task, cancellationToken);
        return document is null
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "La plantilla no está disponible." })
            : File(document.Content, document.ContentType, document.FileName);
    }

    [HttpGet("tasks/{id:guid}/preview")]
    public async Task<IActionResult> PreviewTask(Guid id, [FromQuery] string? tabKey, [FromQuery] string? format,
        [FromServices] ComplianceDocumentExport exporter, [FromServices] CompliancePdfPreview preview,
        CancellationToken cancellationToken)
    {
        var result = await GetTask(id, cancellationToken);
        if (result.Result is not OkObjectResult { Value: DeliverableFormTask task })
            return result.Result!;

        if (format is not (null or "pdf" or "xlsx"))
            return BadRequest(new { message = "El formato de vista previa no es válido." });

        if (format is not null && task.FormatKey == "DiagnosticoInicial" && tabKey == "informe_del_diagnostico")
            tabKey = null;

        if (tabKey is not null && task.Tabs?.Any(tab => tab.TabKey == tabKey) != true)
            return BadRequest(new { message = "La hoja seleccionada no pertenece a este formato." });

        Response.Headers.CacheControl = "private, no-store";
        if (format is not null)
        {
            return Ok(new
            {
                deliverableId = id,
                tabKey,
                previewFormat = "pdf",
                previewUrlOrContent = Url.Action(nameof(PreviewTask), new { id, tabKey }),
                fileName = $"{task.FormatKey}.pdf"
            });
        }

        var document = await exporter.ExportAsync(task, cancellationToken, preview: true, tabKey: tabKey);
        var pdf = document is null ? null : await preview.ConvertAsync(document, cancellationToken);
        if (pdf is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "No se pudo generar la vista previa." });

        Response.Headers.ContentDisposition = "inline";
        return File(pdf, "application/pdf");
    }

    [Authorize(Roles = "User")]
    [HttpPut("tasks/{id:guid}/form")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<ActionResult<DeliverableFormTask>> SaveTask(
        Guid id, SaveDeliverableRequest request, CancellationToken cancellationToken)
    {
        var teacherKey = User.FindFirst("docente_clave")?.Value;
        var email = User.FindFirst("email")?.Value;
        if (string.IsNullOrWhiteSpace(teacherKey) || string.IsNullOrWhiteSpace(email))
            return Forbid();

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (ip is null)
            return BadRequest(new { message = "No se pudo identificar el origen de la solicitud." });

        var result = await service.SaveTaskAsync(id, teacherKey, email, ip, request, cancellationToken);
        return result.Outcome switch
        {
            DeliverableSaveOutcome.Saved => Ok(result.Task),
            DeliverableSaveOutcome.Invalid => UnprocessableEntity(new { message = "Revisa los campos del formulario antes de guardar o entregar." }),
            DeliverableSaveOutcome.Conflict => Conflict(new { message = "El entregable ya fue enviado o cambió. Recarga el formulario." }),
            _ => NotFound()
        };
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("plans")]
    public Task<ActionResult<DeliverableFormTask>> AssignPlan(AssignPlanRequest request, CancellationToken cancellationToken) =>
        AssignDeliverable(new(request.DocenteClave, request.PeriodoId, request.ReportingMonth, "PlanTrabajo"),
            cancellationToken);

    [Authorize(Roles = "Admin")]
    [HttpPost("assignments")]
    public async Task<ActionResult<DeliverableFormTask>> AssignDeliverable(
        AssignDeliverableRequest request, CancellationToken cancellationToken)
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.AssignDeliverableAsync(request, email, ip, cancellationToken);
        return result.Outcome switch
        {
            DeliverableAssignmentOutcome.Created => CreatedAtAction(nameof(GetTask), new { id = result.Task!.Id }, result.Task),
            DeliverableAssignmentOutcome.Existing => Ok(result.Task),
            DeliverableAssignmentOutcome.Conflict => Conflict(new { message = "El docente ya tiene este formato asignado para el periodo." }),
            _ => UnprocessableEntity(new { message = "Selecciona un formato disponible, un docente activo, un periodo válido y un mes del 1 al 12." })
        };
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("tasks/{id:guid}/review")]
    public async Task<ActionResult<DeliverableFormTask>> ReviewTask(Guid id, CancellationToken cancellationToken)
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.ReviewTaskAsync(id, email, ip, cancellationToken);
        return result.Outcome switch
        {
            DeliverableSaveOutcome.Saved => Ok(result.Task),
            DeliverableSaveOutcome.Conflict => Conflict(new { message = "Solo se puede revisar un entregable enviado. Actualiza la vista." }),
            _ => NotFound()
        };
    }
}
