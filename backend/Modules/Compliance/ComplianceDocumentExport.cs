using System.Globalization;
using System.Text;

namespace TecNM.Api.Modules.Compliance;

public sealed record ComplianceDocument(byte[] Content, string ContentType, string FileName);

public sealed class ComplianceDocumentExport(
    PlanWordExport plan, AnnexWordExport annex, ComplianceWorkbookExport spreadsheet)
{
    public async Task<ComplianceDocument?> ExportAsync(DeliverableFormTask task, CancellationToken cancellationToken,
        bool preview = false, string? tabKey = null, string? preferredFormat = null)
    {
        if (task.FormatKey == "Anexo14" && string.Equals(preferredFormat, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            var xlsx = await spreadsheet.ExportAnexo14DynamicAsync(task, cancellationToken);
            var xlsxName = BuildFileName(task, null, "xlsx");
            return xlsx is null ? null : new(xlsx,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsxName);
        }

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
        if (task.FormatKey == "SeguimientoMensual"
            && string.Equals(tabKey, "seguimiento_individual", StringComparison.OrdinalIgnoreCase))
        {
            var studentTag = ResolveIndividualStudentTag(task);
            var safeTag = SanitizeReadableFileNameSegment(studentTag);
            return string.IsNullOrWhiteSpace(safeTag)
                ? $"Seguimiento individual.{extension}"
                : $"Seguimiento individual - {safeTag}.{extension}";
        }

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

    private static string ResolveIndividualStudentTag(DeliverableFormTask task)
    {
        if (task.FormPayload.ValueKind == System.Text.Json.JsonValueKind.Object
            && task.FormPayload.TryGetProperty("tabs", out var tabs) && tabs.ValueKind == System.Text.Json.JsonValueKind.Object
            && tabs.TryGetProperty("seguimiento_individual", out var sheet) && sheet.ValueKind == System.Text.Json.JsonValueKind.Object
            && sheet.TryGetProperty("rows", out var rows) && rows.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            var names = new List<string>();
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != System.Text.Json.JsonValueKind.Object) continue;
                var name = row.TryGetProperty("studentName", out var sn) && sn.ValueKind == System.Text.Json.JsonValueKind.String
                    ? sn.GetString()?.Trim() ?? ""
                    : "";
                var ctrl = row.TryGetProperty("matricula", out var mn) && mn.ValueKind == System.Text.Json.JsonValueKind.String
                    ? mn.GetString()?.Trim() ?? ""
                    : "";
                var candidate = !string.IsNullOrWhiteSpace(name) ? name : ctrl;
                if (!string.IsNullOrWhiteSpace(candidate) && !names.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                    names.Add(candidate);
            }
            if (names.Count == 1) return names[0];
            if (names.Count > 1) return $"{names[0]} y otros";
        }
        return task.DocenteClave;
    }

    private static string SanitizeReadableFileNameSegment(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(raw.Length);
        var prevSpace = false;
        foreach (var ch in raw.Trim())
        {
            if (Array.IndexOf(invalid, ch) >= 0 || ch is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
                continue;
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
                continue;
            }
            sb.Append(ch);
            prevSpace = false;
        }
        var clean = sb.ToString().Trim();
        return clean.Length > 80 ? clean[..80].Trim() : clean;
    }
}
