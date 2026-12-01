using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Compliance;

public sealed class ComplianceService(MainDbContext main, TecNMDbContext tutoring)
{
    public async Task<ComplianceSummaryPage?> GetSummaryAsync(
        ComplianceSummaryQuery query, CancellationToken cancellationToken)
    {
        if (!IsValid(query))
            return null;

        var teachers = main.Teachers.Where(teacher => teacher.IsActive);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            teachers = teachers.Where(teacher => teacher.Key.ToLower().Contains(term)
                || (teacher.FirstName + " " + teacher.LastNames).ToLower().Contains(term));
        }

        var total = await teachers.CountAsync(cancellationToken);
        var page = await teachers.OrderBy(teacher => teacher.Key)
            .Skip((int)Offset(query)).Take(query.Limit)
            .Select(teacher => new { teacher.Key, Name = teacher.FirstName + " " + teacher.LastNames })
            .ToListAsync(cancellationToken);

        if (page.Count == 0)
            return new ComplianceSummaryPage([], query.Page, query.Limit, total);

        var keys = page.Select(teacher => teacher.Key).ToArray();
        var counts = await FilterDeliverables(query).Where(item => keys.Contains(item.TeacherKey))
            .GroupBy(item => item.TeacherKey)
            .Select(group => new
            {
                Key = group.Key,
                Total = group.Count(),
                Pending = group.Count(item => item.Status == "Pending"),
                OnTime = group.Count(item => item.Status == "OnTime"),
                Late = group.Count(item => item.Status == "Late"),
                Delay = group.Sum(item => item.DelayDays)
            })
            .ToDictionaryAsync(item => item.Key, cancellationToken);

        var rows = page.Select(teacher =>
        {
            var count = counts.GetValueOrDefault(teacher.Key);
            return new TeacherComplianceSummary(teacher.Key, teacher.Name, count?.Total ?? 0,
                count?.Pending ?? 0, count?.OnTime ?? 0, count?.Late ?? 0, count?.Delay ?? 0);
        }).ToArray();

        return new ComplianceSummaryPage(rows, query.Page, query.Limit, total);
    }

    public async Task<DeliverableListPage?> GetDeliverablesAsync(
        string teacherKey, ComplianceSummaryQuery query, CancellationToken cancellationToken)
    {
        if (!IsValid(query))
            return null;

        var deliverables = FilterDeliverables(query).Where(item => item.TeacherKey == teacherKey);
        var total = await deliverables.CountAsync(cancellationToken);
        var page = await deliverables.OrderBy(item => item.ReportingMonth)
            .ThenBy(item => item.ReportType).ThenBy(item => item.Id)
            .Skip((int)Offset(query)).Take(query.Limit)
            .Select(item => new DeliverableListItem(item.Id, item.TeacherKey, item.PeriodId,
                item.ReportType == "Asistencia" ? "SeguimientoMensual"
                    : item.ReportType == "Anexo19Final" ? "SeguimientoFinal" : item.ReportType,
                item.ReportingMonth, item.Status, item.DelayDays, item.UpdatedAt, item.ReviewedAt))
            .ToListAsync(cancellationToken);

        return new DeliverableListPage(page, query.Page, query.Limit, total);
    }

    public async Task<DeliverableFormTask?> GetTaskAsync(Guid id, string? teacherKey, CancellationToken cancellationToken)
    {
        var item = await FindTask(id, teacherKey).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return item is null ? null : await ToTaskAsync(item, cancellationToken);
    }

    public async Task<DeliverableSaveResult> SaveTaskAsync(Guid id, string teacherKey, string email,
        string ip, SaveDeliverableRequest request, CancellationToken cancellationToken)
    {
        var item = await FindTask(id, teacherKey).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return new(DeliverableSaveOutcome.NotFound);

        var existingPayload = item.FormPayload;
        var newPayload = item.ReportType is FollowUpWorkbook.MonthlyReportType or FollowUpWorkbook.FinalReportType
            ? FollowUpWorkbook.Merge(item.ReportType, existingPayload, request)
            : ValidateSingleForm(item.ReportType, request);
        if (newPayload is null)
            return new(DeliverableSaveOutcome.Invalid);

        if (item.Status != "Pending")
        {
            if (request.Submit && JsonElement.DeepEquals(existingPayload, newPayload.Value))
                return new(DeliverableSaveOutcome.Saved, await ToTaskAsync(item, cancellationToken));
            return new(DeliverableSaveOutcome.Conflict);
        }

        if (!request.Submit && JsonElement.DeepEquals(existingPayload, newPayload.Value))
            return new(DeliverableSaveOutcome.Saved, await ToTaskAsync(item, cancellationToken));

        item.FormPayload = newPayload.Value;
        item.UpdatedBy = email;
        item.UpdatedIp = ip;
        if (request.Submit)
        {
            item.Status = "OnTime";
            item.DelayDays = 0;
        }

        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            var current = await FindTask(id, teacherKey).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (current is null)
                return new(DeliverableSaveOutcome.NotFound);

            var expectedStatus = request.Submit ? "OnTime" : "Pending";
            if (current.Status != expectedStatus || !JsonElement.DeepEquals(current.FormPayload, newPayload.Value))
                return new(DeliverableSaveOutcome.Conflict);
            item = current;
        }

        return new(DeliverableSaveOutcome.Saved, await ToTaskAsync(item, cancellationToken));
    }

    public async Task<DeliverableAssignmentResult> AssignDeliverableAsync(
        AssignDeliverableRequest request, string email, string ip, CancellationToken cancellationToken)
    {
        var key = request.DocenteClave?.Trim().ToUpperInvariant();
        var reportType = ToReportType(request.FormatKey);
        if (reportType is not ("PlanTrabajo" or "DiagnosticoInicial" or FollowUpWorkbook.MonthlyReportType or FollowUpWorkbook.FinalReportType or "Anexo14" or "Anexo15" or "Anexo19AMensual")
            || string.IsNullOrWhiteSpace(key) || key.Length > 5
            || request.PeriodoId < 1 || request.ReportingMonth is < 1 or > 12)
            return new(DeliverableAssignmentOutcome.Invalid);

        var isMonthly = reportType is FollowUpWorkbook.MonthlyReportType or "Anexo14" or "Anexo15" or "Anexo19AMensual";
        var assignments = tutoring.Deliverables.AsNoTracking().Where(item => !item.IsDeleted
            && item.ReportType == reportType && item.TeacherKey == key && item.PeriodId == request.PeriodoId
            && (!isMonthly || item.ReportingMonth == request.ReportingMonth));

        var existing = await assignments.SingleOrDefaultAsync(cancellationToken);
        if (existing is not null)
            return await ExistingAssignmentAsync(existing, request.ReportingMonth, cancellationToken);

        if (!await main.Teachers.AnyAsync(teacher => teacher.Key == key && teacher.IsActive, cancellationToken)
            || !await main.AcademicPeriods.AnyAsync(period => period.Id == request.PeriodoId, cancellationToken))
            return new(DeliverableAssignmentOutcome.Invalid);

        var item = new TutoringDeliverable
        {
            Id = Guid.NewGuid(),
            TeacherKey = key,
            PeriodId = request.PeriodoId,
            ReportType = reportType,
            ReportingMonth = request.ReportingMonth,
            Status = "Pending",
            CreatedBy = email,
            CreatedIp = ip,
            FormPayload = reportType is FollowUpWorkbook.MonthlyReportType or FollowUpWorkbook.FinalReportType
                ? JsonSerializer.SerializeToElement(new { tabs = new Dictionary<string, JsonElement>() })
                : JsonSerializer.SerializeToElement(new Dictionary<string, string>())
        };
        tutoring.Deliverables.Add(item);

        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_deliverables_active_plan" or "uq_deliverables_active_diagnosis" or "uq_deliverables_active_monthly" or "uq_deliverables_active_final" or "uq_deliverables_active_annex" })
        {
            existing = await assignments.SingleOrDefaultAsync(cancellationToken);
            return existing is null ? new(DeliverableAssignmentOutcome.Conflict)
                : await ExistingAssignmentAsync(existing, request.ReportingMonth, cancellationToken);
        }

        return new(DeliverableAssignmentOutcome.Created, await ToTaskAsync(item, cancellationToken));
    }

    private async Task<DeliverableAssignmentResult> ExistingAssignmentAsync(
        TutoringDeliverable item, short month, CancellationToken cancellationToken) =>
        item.ReportingMonth == month
            ? new(DeliverableAssignmentOutcome.Existing, await ToTaskAsync(item, cancellationToken))
            : new(DeliverableAssignmentOutcome.Conflict);

    public async Task<DeliverableSaveResult> ReviewTaskAsync(
        Guid id, string email, string ip, CancellationToken cancellationToken)
    {
        var item = await FindTask(id, null).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return new(DeliverableSaveOutcome.NotFound);
        if (item.Status == "Pending")
            return new(DeliverableSaveOutcome.Conflict);

        if (item.ReviewedAt is null)
        {
            var reviewedAt = DateTimeOffset.UtcNow;
            item.ReviewedAt = reviewedAt.AddTicks(-(reviewedAt.Ticks % TimeSpan.TicksPerMicrosecond));
            item.ReviewedBy = item.UpdatedBy = email;
            item.ReviewedIp = item.UpdatedIp = ip;
            try
            {
                await tutoring.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                var current = await FindTask(id, null).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
                if (current is null)
                    return new(DeliverableSaveOutcome.NotFound);
                if (current.ReviewedAt is null)
                    return new(DeliverableSaveOutcome.Conflict);
                item = current;
            }
        }

        return new(DeliverableSaveOutcome.Saved, await ToTaskAsync(item, cancellationToken));
    }

    private IQueryable<TutoringDeliverable> FindTask(Guid id, string? teacherKey) =>
        tutoring.Deliverables.Where(item => item.Id == id && !item.IsDeleted
            && (item.ReportType == "PlanTrabajo" || item.ReportType == "DiagnosticoInicial"
                || item.ReportType == FollowUpWorkbook.MonthlyReportType || item.ReportType == FollowUpWorkbook.FinalReportType
                || item.ReportType == "Anexo14" || item.ReportType == "Anexo15" || item.ReportType == "Anexo19AMensual")
            && (teacherKey == null || item.TeacherKey == teacherKey));

    private async Task<DeliverableFormTask> ToTaskAsync(TutoringDeliverable item, CancellationToken cancellationToken)
    {
        var teacherName = await main.Teachers.Where(teacher => teacher.Key == item.TeacherKey)
            .Select(teacher => teacher.FirstName + " " + teacher.LastNames)
            .SingleOrDefaultAsync(cancellationToken);
        var prefilledData = new Dictionary<string, string>();
        if (teacherName is not null)
            prefilledData["docente_nombre"] = teacherName;

        if (item.ReportType is FollowUpWorkbook.MonthlyReportType or FollowUpWorkbook.FinalReportType)
        {
            var period = await main.AcademicPeriods.Where(period => period.Id == item.PeriodId)
                .Select(period => period.Label).SingleOrDefaultAsync(cancellationToken);
            if (period is not null)
                prefilledData["periodo"] = period;
        }

        return new DeliverableFormTask(item.Id, item.TeacherKey, item.PeriodId, item.ReportingMonth, item.Status,
            item.DelayDays, item.UpdatedAt, prefilledData, item.FormPayload, item.ReviewedAt,
            item.ReportType switch
            {
                FollowUpWorkbook.MonthlyReportType => "SeguimientoMensual",
                FollowUpWorkbook.FinalReportType => "SeguimientoFinal",
                _ => item.ReportType
            });
    }

    private static JsonElement? ValidateSingleForm(string reportType, SaveDeliverableRequest request)
    {
        if (request.TabKey is not null)
            return null;
        var valid = reportType switch
        {
            "DiagnosticoInicial" => IsValidDiagnosis(request.FormPayload, request.Submit),
            "PlanTrabajo" => IsValidPlan(request.FormPayload, request.Submit),
            _ => StandaloneAnnex.IsValid(reportType, request.FormPayload, request.Submit)
        };
        return valid ? request.FormPayload : null;
    }

    private static bool IsValidDiagnosis(JsonElement payload, bool submit)
    {
        if (payload.ValueKind != JsonValueKind.Object
            || !TryReadCount(payload, "totalReceivedStudents", out var total)
            || !TryReadCount(payload, "droppedOutCount", out var dropped)
            || !TryReadCount(payload, "approvedCount", out var approved)
            || !TryReadCount(payload, "failedCount", out var failed)
            || dropped > total || (long)approved + failed > total)
            return false;

        string[] textFields = ["tutorName", "reportDate", "groupName", "shift", "periodLabel",
            "dropoutReasons", "groupCharacteristics"];
        if (textFields.Any(key => payload.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.String))
            return false;

        if (!submit)
            return true;

        string[] required = ["tutorName", "groupName", "periodLabel", "groupCharacteristics"];
        return required.All(key => HasText(payload, key))
            && payload.TryGetProperty("reportDate", out var date)
            && DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _)
            && payload.TryGetProperty("shift", out var shift) && shift.GetString() is "Matutino" or "Vespertino"
            && (dropped == 0 || HasText(payload, "dropoutReasons"))
            && (long)approved + failed + dropped <= total;
    }

    private static bool HasText(JsonElement payload, string key) =>
        payload.TryGetProperty(key, out var value) && !string.IsNullOrWhiteSpace(value.GetString());

    private static bool TryReadCount(JsonElement payload, string key, out int count)
    {
        count = 0;
        return payload.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out count) && count >= 0;
    }

    private static bool IsValidPlan(JsonElement payload, bool submit)
    {
        if (payload.ValueKind != JsonValueKind.Object)
            return false;

        string[] textFields = ["semesterLabel", "groupSemester", "career", "shift", "generalObjective",
            "monthlyActivitiesNotes", "tutorName", "signatureMode", "signatureDataUrl"];
        string[] confirmationFields = ["monthlyActivitiesConfirmed", "tutorSignatureConfirmed"];
        if (textFields.Any(key => payload.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.String)
            || confirmationFields.Any(key => payload.TryGetProperty(key, out var value)
                && value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)))
        {
            return false;
        }

        if (!payload.TryGetProperty("sessions", out var sessions))
            return !submit;
        if (sessions.ValueKind != JsonValueKind.Array || sessions.GetArrayLength() != 16)
            return false;

        string[] sessionFields = ["title", "objective", "strategicActivities"];
        foreach (var session in sessions.EnumerateArray())
        {
            if (session.ValueKind != JsonValueKind.Object
                || (session.TryGetProperty("dateRange", out var date) && date.ValueKind != JsonValueKind.String)
                || sessionFields.Any(key => session.TryGetProperty(key, out var value)
                    ? value.ValueKind != JsonValueKind.String || (submit && string.IsNullOrWhiteSpace(value.GetString()))
                    : submit))
                return false;
        }

        string[] requiredFields = ["semesterLabel", "groupSemester", "career", "generalObjective"];
        return !submit || (requiredFields.All(key => payload.TryGetProperty(key, out var value)
            && !string.IsNullOrWhiteSpace(value.GetString()))
            && confirmationFields.All(key => payload.TryGetProperty(key, out var value)
                && value.ValueKind == JsonValueKind.True));
    }

    private IQueryable<TutoringDeliverable> FilterDeliverables(ComplianceSummaryQuery query)
    {
        var deliverables = tutoring.Deliverables.AsNoTracking().Where(item =>
            !item.IsDeleted && item.PeriodId == query.PeriodoId);

        if (query.Month is { } month)
            deliverables = deliverables.Where(item => item.ReportingMonth == month);

        if (ToReportType(query.FormatKey) is { } reportType)
            deliverables = deliverables.Where(item => item.ReportType == reportType);

        if (query.Status is { } status)
            deliverables = deliverables.Where(item => item.Status == status);

        return deliverables;
    }

    private static long Offset(ComplianceSummaryQuery query) => (query.Page - 1L) * query.Limit;

    private static bool IsValid(ComplianceSummaryQuery query) =>
        query.PeriodoId > 0 && query.Page > 0 && query.Limit is >= 1 and <= 100
        && Offset(query) <= int.MaxValue && query.Month is null or (>= 1 and <= 12)
        && (query.FormatKey is null || ToReportType(query.FormatKey) is not null)
        && query.Status is null or "Pending" or "OnTime" or "Late";

    private static string? ToReportType(string? formatKey) => formatKey switch
    {
        "SeguimientoMensual" => FollowUpWorkbook.MonthlyReportType,
        "SeguimientoFinal" => FollowUpWorkbook.FinalReportType,
        "PlanTrabajo" or "DiagnosticoInicial" or "Anexo14" or "Anexo15" or "Anexo19AMensual"
            => formatKey,
        _ => null
    };
}
