using System.Globalization;
using System.Text;

namespace TecNM.Api.Modules.Compliance;

public sealed record ComplianceDocument(byte[] Content, string ContentType, string FileName);

public sealed class ComplianceDocumentExport(
    PlanWordExport plan, AnnexWordExport annex, ComplianceWorkbookExport spreadsheet)
{
    public async Task<ComplianceDocument?> ExportAsync(DeliverableFormTask task, CancellationToken cancellationToken,
        bool preview = false, string? tabKey = null)
    {
        if (task.FormatKey is "PlanTrabajo" or "Anexo14" or "Anexo15" or "Anexo19AMensual")
        {
            var isPlan = task.FormatKey == "PlanTrabajo";
            var word = isPlan ? await plan.ExportAsync(task, cancellationToken)
                : await annex.ExportAsync(task, cancellationToken);
            var wordName = BuildFileName(task, null, "docx");
            return word is null ? null : new(word,
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document", wordName);
        }

        var workbook = await spreadsheet.ExportAsync(task, preview, tabKey, cancellationToken);
        var workbookName = BuildFileName(task, tabKey, "xlsx");
        return workbook is null ? null : new(workbook,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", workbookName);
    }

    internal static string BuildFileName(DeliverableFormTask task, string? tabKey, string extension)
    {
        var formatSlug = task.FormatKey switch
        {
            "PlanTrabajo" => "Plan-de-Trabajo",
            "DiagnosticoInicial" => "Informe-Diagnostico",
            "Anexo14" => "Anexo-14",
            "Anexo15" => "Anexo-15",
            "Anexo19AMensual" => "Anexo-19A",
            "SeguimientoMensual" => "Seguimiento-Mensual",
            "SeguimientoFinal" => "Seguimiento-Final",
            _ => SanitizeSegment(task.FormatKey)
        };
        var periodRaw = task.PrefilledData.GetValueOrDefault("periodo") ?? $"Periodo-{task.PeriodoId}";
        var periodSlug = SanitizeSegment(periodRaw);
        var teacherSlug = SanitizeSegment(task.DocenteClave);
        var deliverySlug = task.DeliveryReport is { } report
            ? $"Entrega{report.Number}"
            : task.ReportingMonth > 0
                ? $"Mes{task.ReportingMonth:00}"
                : null;
        var sheetSlug = !string.IsNullOrWhiteSpace(tabKey) ? SanitizeSegment(tabKey) : null;

        var parts = new[] { formatSlug, periodSlug, teacherSlug, deliverySlug, sheetSlug }
            .Where(part => !string.IsNullOrWhiteSpace(part));
        return $"{string.Join("_", parts)}.{extension}";
    }

    internal static string SanitizeSegment(string raw)
    {
        var normalized = raw.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        var previousDash = false;
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(ch) || ch == '_')
            {
                builder.Append(ch);
                previousDash = false;
            }
            else if (!previousDash && builder.Length > 0)
            {
                builder.Append('-');
                previousDash = true;
            }
        }
        return builder.ToString().Trim('-');
    }
}
