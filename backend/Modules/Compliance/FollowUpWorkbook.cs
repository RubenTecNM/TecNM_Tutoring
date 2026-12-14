using System.Globalization;
using System.Text.Json;

namespace TecNM.Api.Modules.Compliance;

internal static class FollowUpWorkbook
{
    internal const string MonthlyReportType = "Asistencia";
    internal const string FinalReportType = "Anexo19Final";

    internal static IReadOnlyList<DeliverableTab> MonthlyTabs { get; } =
    [
        new("anexo_14_trayectoria_academica", "Anexo 14 Trayectoria Académica"),
        new("anexo_15_desempeno_acad", "Anexo 15 Desempeño Académico"),
        new("seguimiento_ind_reprob", "Seguimiento de índices de reprobación"),
        new("anexo_19a_mensual_tutor", "Anexo 19A Mensual del Tutor"),
        new("seguimiento_individual", "Seguimiento Individual"),
        new("lista_asistencia", "Lista de Asistencia")
    ];

    internal static IReadOnlyList<DeliverableTab> FinalTabs { get; } =
    [
        new("anexo_19_reporte_semestral", "Anexo 19 Reporte Semestral"),
        new(PhotoEvidenceService.TabKey, "Informe final de tutores", RequiresPhotoEvidence: true),
        new("resultados_indice_reprob", "Resultados del índice de reprobación"),
        new("caracteristicas_gpo", "Características del grupo")
    ];

    internal static JsonElement? Merge(string reportType, JsonElement workbook, SaveDeliverableRequest request)
    {
        var allowedTabs = reportType == FinalReportType ? FinalTabs : MonthlyTabs;
        var key = request.TabKey;
        var sheet = request.FormPayload;
        if (key is null || !allowedTabs.Any(tab => tab.TabKey == key) || !IsValidSheet(key, sheet))
            return null;

        var tabs = workbook.ValueKind == JsonValueKind.Object
            && workbook.TryGetProperty("tabs", out var existing) && existing.ValueKind == JsonValueKind.Object
            ? existing.EnumerateObject().ToDictionary(tab => tab.Name, tab => tab.Value)
            : new Dictionary<string, JsonElement>();
        tabs[key] = sheet;

        if (request.Submit && (!allowedTabs.All(tab => tabs.TryGetValue(tab.TabKey, out var data)
            && IsValidSheet(tab.TabKey, data)) || !HasConfirmedSignature(sheet)))
            return null;

        return JsonSerializer.SerializeToElement(new { tabs });
    }

    private static bool IsValidSheet(string key, JsonElement sheet) =>
        sheet.ValueKind == JsonValueKind.Object
        && sheet.TryGetProperty("sheetKey", out var sheetKey) && sheetKey.ValueKind == JsonValueKind.String
        && sheetKey.GetString() == key
        && sheet.TryGetProperty("header", out var header) && header.ValueKind == JsonValueKind.Object
        && header.EnumerateObject().All(field => field.Value.ValueKind == JsonValueKind.String)
        && sheet.TryGetProperty("signature", out var signature) && signature.ValueKind == JsonValueKind.Object
        && signature.EnumerateObject().All(field => field.Name == "confirmed"
            ? field.Value.ValueKind is JsonValueKind.True or JsonValueKind.False
            : field.Value.ValueKind == JsonValueKind.String)
        && (key switch
        {
            "informe_final_tutores" => IsValidFinalReport(sheet),
            "caracteristicas_gpo" => HasOnlyTextFields(sheet, "groupDescription", "strengths",
                "opportunityAreas", "recommendations"),
            "lista_asistencia" => IsValidAttendanceSheet(sheet),
            _ => HasValidRows(sheet, "rows", row => IsValidRow(key, row))
        });

    private static bool IsValidAttendanceSheet(JsonElement sheet)
    {
        if (sheet.TryGetProperty("sessions", out var sessions))
        {
            if (sessions.ValueKind != JsonValueKind.Array)
                return false;
            var count = sessions.GetArrayLength();
            if (count < 1 || count > 31)
                return false;
            if (!sessions.EnumerateArray().All(s => s.ValueKind == JsonValueKind.Object
                && (!s.TryGetProperty("date", out var d) || d.ValueKind == JsonValueKind.String)))
                return false;
        }
        return HasValidRows(sheet, "rows", row =>
            !row.TryGetProperty("sessions", out var marks)
            || (marks.ValueKind == JsonValueKind.Array
                && marks.EnumerateArray().All(m => m.ValueKind is JsonValueKind.True or JsonValueKind.False)));
    }

    private static bool HasValidRows(JsonElement sheet, string key, Func<JsonElement, bool> isValidRow) =>
        sheet.TryGetProperty(key, out var rows) && rows.ValueKind == JsonValueKind.Array
        && rows.EnumerateArray().All(row => row.ValueKind == JsonValueKind.Object && isValidRow(row));

    private static bool HasOnlyTextFields(JsonElement sheet, params string[] keys) =>
        keys.All(key => sheet.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String);

    private static bool IsValidFinalReport(JsonElement sheet) =>
        TryCount(sheet, "totalStudents", out var total)
        && TryCount(sheet, "droppedOutCount", out var dropped) && dropped <= total
        && TryCount(sheet, "approvedCount", out var approved)
        && TryCount(sheet, "failedCount", out var failed) && (long)approved + failed <= total
        && HasOnlyTextFields(sheet, "activitiesPerformed", "dropoutReasons", "goalsMetSummary", "tutorialFeedback")
        && HasValidRows(sheet, "failureCausesBySubject", row => TryCount(row, "students", out _));

    private static bool HasConfirmedSignature(JsonElement sheet) =>
        sheet.GetProperty("signature").TryGetProperty("confirmed", out var value)
        && value.ValueKind == JsonValueKind.True;

    private static bool IsValidRow(string key, JsonElement row) => key switch
    {
        "anexo_14_trayectoria_academica" => row.TryGetProperty("incidences", out var incidences)
            && incidences.ValueKind == JsonValueKind.Array
            && incidences.EnumerateArray().All(code => code.ValueKind == JsonValueKind.Number
                && code.TryGetInt32(out var number) && number is >= 1 and <= 7),
        "anexo_15_desempeno_acad" => row.TryGetProperty("topics", out var topics)
            && topics.ValueKind == JsonValueKind.Array && topics.GetArrayLength() == 8
            && topics.EnumerateArray().All(IsValidPercentage),
        "seguimiento_ind_reprob" => TryCount(row, "enrolled", out var enrolled)
            && TryCount(row, "failed", out var failed) && failed <= enrolled,
        "resultados_indice_reprob" => row.TryGetProperty("units", out var units)
            && units.ValueKind == JsonValueKind.Array && units.GetArrayLength() == 8
            && units.EnumerateArray().All(IsValidPercentage),
        "anexo_19a_mensual_tutor" or "anexo_19_reporte_semestral" => TryCount(row, "groupCount", out _)
            && TryCount(row, "individualCount", out _) && TryCount(row, "referredCount", out _),
        _ => true
    };

    internal static bool IsValidPercentage(JsonElement grade)
    {
        if (grade.ValueKind != JsonValueKind.String)
            return false;
        var text = grade.GetString()!;
        return string.IsNullOrWhiteSpace(text) || (decimal.TryParse(text, NumberStyles.Float,
            CultureInfo.InvariantCulture, out var number) && number is >= 0 and <= 100);
    }

    internal static bool TryCount(JsonElement row, string key, out int count)
    {
        count = 0;
        if (!row.TryGetProperty(key, out var field) || field.ValueKind != JsonValueKind.String)
            return false;
        var text = field.GetString();
        return string.IsNullOrWhiteSpace(text) || (int.TryParse(text, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out count) && count >= 0);
    }
}
