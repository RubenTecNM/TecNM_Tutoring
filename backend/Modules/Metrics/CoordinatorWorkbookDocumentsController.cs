using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TecNM.Api.Modules.Compliance;

namespace TecNM.Api.Modules.Metrics;

[ApiController]
[Authorize(Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/metrics/workbooks/{workbookId}")]
public sealed class CoordinatorWorkbookDocumentsController(CoordinatorWorkbookDocuments documents, CompliancePdfPreview pdf,
    ILogger<CoordinatorWorkbookDocumentsController> logger) : ControllerBase
{
    [HttpGet("preview")]
    public async Task<IActionResult> Preview(string workbookId, [FromQuery] string? tabKey, [FromQuery] string format = "pdf",
        CancellationToken cancellationToken = default)
    {
        if (format is not ("pdf" or "xlsx"))
            return BadRequest(new { message = "Selecciona una vista previa PDF o XLSX." });

        return await GenerateAsync(workbookId, tabKey, format, cancellationToken);
    }

    [HttpGet("export")]
    public Task<IActionResult> Export(string workbookId, [FromQuery] string? tabKey, CancellationToken cancellationToken) =>
        GenerateAsync(workbookId, tabKey, "download", cancellationToken);

    private async Task<IActionResult> GenerateAsync(string workbookId, string? tabKey, string format, CancellationToken cancellationToken)
    {
        try
        {
            var document = await documents.GenerateAsync(workbookId, tabKey, format == "pdf", cancellationToken);
            if (document is null)
                return NotFound(new { message = "El libro o la pestaña solicitada no está disponible." });
            if (format == "download")
                return File(document.Content, document.ContentType, document.FileName);
            if (format == "xlsx")
                return Ok(ComplianceWorksheetPreview.Read(document.Content));

            var content = await pdf.ConvertAsync(document, cancellationToken);
            return content is null
                ? StatusCode(503, new { message = "No se pudo generar el PDF. Intenta de nuevo o abre la vista XLSX." })
                : File(content, "application/pdf");
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            logger.LogWarning(error, "No se pudo generar el documento de coordinación {WorkbookId}.", workbookId);
            return StatusCode(503, new { message = "No se pudo generar el documento con la plantilla de coordinación." });
        }
    }
}
