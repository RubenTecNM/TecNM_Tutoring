using System.Text.Json;

namespace TecNM.Api.Modules.Compliance;

internal static class StandaloneAnnex
{
    internal static bool IsValid(string format, JsonElement form, bool submit) =>
        form.ValueKind == JsonValueKind.Object && (format switch
        {
            "Anexo14" => IsValidTrajectory(form, submit),
            "Anexo15" => IsValidPerformance(form, submit),
            "Anexo19AMensual" => IsValidMonthlyReport(form, submit),
            _ => false
        });

    private static bool IsValidTrajectory(JsonElement form, bool submit)
    {
        if (!HasNonnegativeInteger(form, "individualSessions") || !HasNonnegativeInteger(form, "groupSessions"))
            return false;
        if (!HasTextTypes(form, "instituteName", "career", "semester", "monthLabel", "tutorName", "groupName",
            "classroom", "partialEvaluation", "observations", "reportDate", "signatureMode", "signatureDataUrl",
            "coordinatorName"))
            return false;
        if (!form.TryGetProperty("subjects", out var subjects) || subjects.ValueKind != JsonValueKind.Array)
            return false;
        var subjectCount = subjects.GetArrayLength();
        if (subjectCount == 0 || subjectCount > 30
            || !subjects.EnumerateArray().All(subject => subject.ValueKind == JsonValueKind.String))
            return false;

        var studentsValid = HasRows(form, "students", row =>
            HasTextTypes(row, "controlNumber", "studentName", "observations")
            && row.TryGetProperty("incidencesBySubject", out var codes) && codes.ValueKind == JsonValueKind.Object
            && codes.EnumerateObject().All(field => int.TryParse(field.Name, out var index) && index >= 0 && index < subjectCount
                && field.Value.ValueKind == JsonValueKind.Array && field.Value.EnumerateArray().All(code =>
                    code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out var number) && number is >= 1 and <= 7))
            && (!submit || HasText(row, "controlNumber", "studentName")));

        return studentsValid
            && (!submit || (HasText(form, "instituteName", "career", "semester", "groupName", "observations") && IsSigned(form)));
    }

    private static bool IsValidPerformance(JsonElement form, bool submit) =>
        HasTextTypes(form, "semester", "studentName", "studentControlNumber") && HasRows(form, "subjects", row =>
            HasTextTypes(row, "subjectName", "observations")
            && row.TryGetProperty("topics", out var topics) && topics.ValueKind == JsonValueKind.Array
            && topics.GetArrayLength() == 8 && topics.EnumerateArray().All(FollowUpWorkbook.IsValidPercentage))
        && (!submit || (HasText(form, "semester", "studentName")
            && form.GetProperty("subjects").EnumerateArray().Any(row => HasText(row, "subjectName"))));

    private static bool IsValidMonthlyReport(JsonElement form, bool submit) =>
        HasTextTypes(form, "instituteName", "tutorName", "reportDate", "educationalProgram", "groupName", "scheduleHour",
            "observations", "deliveryDate", "tutorSignedAt", "signatureMode", "signatureDataUrl", "coordinatorName", "departmentHeadName")
        && HasRows(form, "students", row => HasTextTypes(row, "studentName", "referredArea")
            && FollowUpWorkbook.TryCount(row, "groupTutoringCount", out _)
            && FollowUpWorkbook.TryCount(row, "individualTutoringCount", out _)
            && FollowUpWorkbook.TryCount(row, "referredCount", out var referred)
            && (referred == 0 || HasText(row, "referredArea")))
        && (!submit || (HasText(form, "instituteName", "tutorName", "groupName", "scheduleHour", "observations")
            && IsSigned(form) && form.GetProperty("students").EnumerateArray().Any(row => HasText(row, "studentName"))));

    private static bool HasNonnegativeInteger(JsonElement item, string key) =>
        item.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.Number
        && field.TryGetInt32(out var value) && value >= 0;

    private static bool HasRows(JsonElement item, string key, Func<JsonElement, bool> validate) =>
        item.TryGetProperty(key, out var rows) && rows.ValueKind == JsonValueKind.Array
        && rows.EnumerateArray().All(row => row.ValueKind == JsonValueKind.Object && validate(row));

    private static bool HasText(JsonElement item, params string[] keys) =>
        keys.All(key => item.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(field.GetString()));

    private static bool HasTextTypes(JsonElement item, params string[] keys) =>
        keys.All(key => !item.TryGetProperty(key, out var field) || field.ValueKind == JsonValueKind.String);

    private static bool IsSigned(JsonElement form) =>
        form.TryGetProperty("tutorSignatureConfirmed", out var signed) && signed.ValueKind == JsonValueKind.True;
}
