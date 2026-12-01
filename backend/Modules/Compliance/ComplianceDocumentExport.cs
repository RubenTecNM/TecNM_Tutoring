namespace TecNM.Api.Modules.Compliance;

public sealed record ComplianceDocument(byte[] Content, string ContentType, string FileName);

public sealed class ComplianceDocumentExport(
    PlanWordExport plan, AnnexWordExport annex, ComplianceWorkbookExport spreadsheet)
{
    public async Task<ComplianceDocument?> ExportAsync(DeliverableFormTask task, CancellationToken cancellationToken,
        bool preview = false, string? tabKey = null)
    {
        var name = $"{task.DocenteClave}-{task.PeriodoId}";
        if (task.FormatKey is "PlanTrabajo" or "Anexo14" or "Anexo15" or "Anexo19AMensual")
        {
            var isPlan = task.FormatKey == "PlanTrabajo";
            var word = isPlan ? await plan.ExportAsync(task, cancellationToken)
                : await annex.ExportAsync(task, cancellationToken);
            var wordName = isPlan ? $"Plan-de-Trabajo-{name}.docx"
                : $"{task.FormatKey}-{name}-{task.ReportingMonth:00}.docx";
            return word is null ? null : new(word,
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document", wordName);
        }

        var workbook = await spreadsheet.ExportAsync(task, preview, tabKey, cancellationToken);
        var workbookName = task.FormatKey == "SeguimientoMensual" ? $"Seguimiento-Mensual-{name}-{task.ReportingMonth:00}.xlsx"
            : task.FormatKey == "SeguimientoFinal" ? $"Seguimiento-Final-{name}.xlsx"
            : $"Diagnostico-Inicial-{name}.xlsx";
        return workbook is null ? null : new(workbook,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", workbookName);
    }
}
