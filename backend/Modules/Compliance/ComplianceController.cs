using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Compliance;

[ApiController]
[Authorize(Roles = "Admin,Reviewer,User")]
[Route("api/compliance")]
public sealed class ComplianceController(ComplianceService service, PhotoEvidenceService photoEvidence) : ControllerBase
{
    [Authorize(Roles = "Admin,Reviewer")]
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
        var isStaff = User.IsInRole("Admin") || User.IsInRole("Reviewer");
        if (string.IsNullOrWhiteSpace(teacherKey)
            || (!isStaff && teacherKey != currentTeacher))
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
        var isStaff = User.IsInRole("Admin") || User.IsInRole("Reviewer");
        if (!isStaff && string.IsNullOrWhiteSpace(teacherKey))
            return Forbid();

        var result = await service.GetTaskAsync(id, isStaff ? null : teacherKey, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("tasks/{id:guid}/export")]
    public async Task<IActionResult> ExportTask(Guid id, [FromQuery] string? tabKey, [FromQuery] string? format,
        [FromServices] ComplianceDocumentExport exporter, CancellationToken cancellationToken)
    {
        var result = await GetTask(id, cancellationToken);
        if (result.Result is not OkObjectResult { Value: DeliverableFormTask task })
            return result.Result!;

        if (task.FormatKey == "DiagnosticoInicial" && tabKey == "informe_del_diagnostico")
            tabKey = null;

        if (tabKey is not null && task.Tabs?.Any(tab => tab.TabKey == tabKey) != true)
            return BadRequest(new { message = "La hoja seleccionada no pertenece a este formato." });

        var document = await exporter.ExportAsync(task, cancellationToken, preview: false, tabKey: tabKey, preferredFormat: format);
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

    [HttpGet("tasks/{id:guid}/preview/worksheets")]
    public async Task<IActionResult> PreviewWorksheets(Guid id, [FromQuery] string? tabKey,
        [FromServices] ComplianceDocumentExport exporter, CancellationToken cancellationToken)
    {
        var result = await GetTask(id, cancellationToken);
        if (result.Result is not OkObjectResult { Value: DeliverableFormTask task })
            return result.Result!;

        if (task.FormatKey is not ("DiagnosticoInicial" or "SeguimientoMensual" or "SeguimientoFinal"))
            return UnprocessableEntity(new { message = "El formato no tiene una vista previa de hojas." });

        if (task.FormatKey == "DiagnosticoInicial" && tabKey == "informe_del_diagnostico")
            tabKey = null;
        if (tabKey is not null && task.Tabs?.Any(tab => tab.TabKey == tabKey) != true)
            return BadRequest(new { message = "La hoja seleccionada no pertenece a este formato." });

        Response.Headers.CacheControl = "private, no-store";
        var document = await exporter.ExportAsync(task, cancellationToken, preview: true, tabKey: tabKey);
        return document is null
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "No se pudo generar la vista previa de hojas." })
            : Ok(ComplianceWorksheetPreview.Read(document.Content));
    }

    [HttpGet("tasks/{id:guid}/evidence/{evidenceId:guid}")]
    public async Task<IActionResult> GetEvidence(Guid id, Guid evidenceId, CancellationToken cancellationToken)
    {
        var teacherKey = User.FindFirst("docente_clave")?.Value;
        var isStaff = User.IsInRole("Admin") || User.IsInRole("Reviewer");
        if (!isStaff && string.IsNullOrWhiteSpace(teacherKey))
            return Forbid();

        var photo = await photoEvidence.ReadAsync(id, evidenceId, isStaff ? null : teacherKey, cancellationToken);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return photo is null ? NotFound() : File(photo.Content, photo.ContentType);
    }

    [Authorize(Roles = "User")]
    [HttpPost("tasks/{id:guid}/form")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PhotoEvidenceService.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PhotoEvidenceService.MaxRequestBytes,
        ValueLengthLimit = PhotoEvidenceService.MaxFormBytes)]
    public Task<ActionResult<DeliverableFormTask>> SaveTaskWithEvidence(
        Guid id, [FromForm] SaveDeliverableMultipart request, CancellationToken cancellationToken)
    {
        if (request.PhotoEvidenceFiles is not { Count: > 0 } files || string.IsNullOrWhiteSpace(request.FormPayload))
            return Task.FromResult<ActionResult<DeliverableFormTask>>(BadRequest(new { message = "Envía el formulario y al menos una imagen." }));

        JsonElement payload;
        try
        {
            payload = JsonSerializer.Deserialize<JsonElement>(request.FormPayload);
        }
        catch (JsonException)
        {
            return Task.FromResult<ActionResult<DeliverableFormTask>>(BadRequest(new { message = "El contenido del formulario no es válido." }));
        }

        return SaveTaskCore(id, new(payload, request.Submit, request.TabKey), files, cancellationToken);
    }

    [Authorize(Roles = "User")]
    [HttpPut("tasks/{id:guid}/form")]
    [RequestSizeLimit(PhotoEvidenceService.MaxFormBytes)]
    public Task<ActionResult<DeliverableFormTask>> SaveTask(
        Guid id, SaveDeliverableRequest request, CancellationToken cancellationToken) =>
        SaveTaskCore(id, request, [], cancellationToken);

    private async Task<ActionResult<DeliverableFormTask>> SaveTaskCore(
        Guid id, SaveDeliverableRequest request, IReadOnlyList<IFormFile> files, CancellationToken cancellationToken)
    {
        var teacherKey = User.FindFirst("docente_clave")?.Value;
        var email = User.FindFirst("email")?.Value;
        if (string.IsNullOrWhiteSpace(teacherKey) || string.IsNullOrWhiteSpace(email))
            return Forbid();

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (ip is null)
            return BadRequest(new { message = "No se pudo identificar el origen de la solicitud." });

        var result = await service.SaveTaskAsync(id, teacherKey, email, ip, request, cancellationToken, files);
        return result.Outcome switch
        {
            DeliverableSaveOutcome.Saved => Ok(result.Task),
            DeliverableSaveOutcome.Blocked => Conflict(new
            {
                code = "DELIVERY_SEQUENCE_BLOCKED",
                message = $"Completa el informe {result.BlockingReport!.Number} antes de continuar.",
                blockingReport = result.BlockingReport
            }),
            DeliverableSaveOutcome.EvidenceCount => UnprocessableEntity(new { message = "El máximo es de 10 fotografías por entrega." }),
            DeliverableSaveOutcome.EvidenceSize => StatusCode(StatusCodes.Status413PayloadTooLarge,
                new { message = "Cada fotografía puede pesar hasta 5 MB." }),
            DeliverableSaveOutcome.EvidenceType => StatusCode(StatusCodes.Status415UnsupportedMediaType,
                new { message = "Cada archivo debe ser una imagen JPG, PNG o WEBP válida." }),
            DeliverableSaveOutcome.SignatureRequired => UnprocessableEntity(new
            {
                code = "TUTOR_SIGNATURE_REQUIRED",
                message = "Debes cargar tu firma digital en 'Asignación y listas' (/roster) antes de firmar y entregar el Anexo 14."
            }),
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
    [HttpPost("assignments/report")]
    public async Task<ActionResult<AssignReportDeliverablesResponse>> AssignReportDeliverables(
        AssignReportDeliverablesRequest request, CancellationToken cancellationToken)
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.AssignReportDeliverablesAsync(request, email, ip, cancellationToken);
        return result is null
            ? UnprocessableEntity(new { message = "Selecciona un docente activo, periodo e informe válido (1 al 4)." })
            : Ok(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("assignments/{id:guid}")]
    public async Task<IActionResult> UnassignDeliverable(Guid id, CancellationToken cancellationToken)
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var outcome = await service.UnassignDeliverableAsync(id, email, ip, cancellationToken);
        return outcome switch
        {
            DeliverableUnassignOutcome.Deleted => NoContent(),
            DeliverableUnassignOutcome.Conflict => Conflict(new { message = "No se puede desasignar un formato que ya fue elaborado, enviado o firmado." }),
            _ => NotFound()
        };
    }

    [Authorize(Roles = "Reviewer,Admin")]
    [HttpPost("tasks/{id:guid}/verify")]
    [HttpPut("tasks/{id:guid}/verify")]
    public async Task<ActionResult<DeliverableFormTask>> VerifyTask(
        Guid id, [FromBody] VerifyDeliverableRequest? request, CancellationToken cancellationToken)
    {
        var email = User.FindFirst("email")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(email) || ip is null)
            return Forbid();

        var result = await service.VerifyTaskAsync(id, email, ip, request?.Notes, cancellationToken);
        return result.Outcome switch
        {
            DeliverableSaveOutcome.Saved => Ok(result.Task),
            DeliverableSaveOutcome.Conflict => Conflict(new { message = "Solo se puede dar luz verde a un entregable enviado." }),
            _ => NotFound()
        };
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("tasks/{id:guid}/review")]
    [HttpPost("tasks/{id:guid}/authorize-sign")]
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
            DeliverableSaveOutcome.Conflict => Conflict(new { message = "Solo se puede autorizar y firmar un entregable enviado. Actualiza la vista." }),
            _ => NotFound()
        };
    }
}
