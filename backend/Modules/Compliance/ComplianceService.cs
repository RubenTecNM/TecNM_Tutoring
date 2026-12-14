using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Compliance;

public sealed class ComplianceService(TecNMDbContext tutoring, DeliveryScheduleService schedule,
    TimeProvider clock, PhotoEvidenceService photoEvidence, TutorGroupAssignmentService groupAssignments)
{
    private static readonly TimeZoneInfo CampusTimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Monterrey");
    private static readonly StringComparer SpanishNameComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("es-MX"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    public async Task<ComplianceSummaryPage?> GetSummaryAsync(
        ComplianceSummaryQuery query, CancellationToken cancellationToken)
    {
        if (!IsValid(query))
            return null;

        var teachers = tutoring.Users.AsNoTracking().Where(user => user.IsActive && user.DocenteClave != null);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            teachers = teachers.Where(user => user.DocenteClave!.ToLower().Contains(term)
                || user.Name.ToLower().Contains(term));
        }

        var allTeachers = await teachers
            .Select(user => new { Key = user.DocenteClave!, user.Name })
            .ToListAsync(cancellationToken);
        var total = allTeachers.Count;
        if (total == 0)
            return new ComplianceSummaryPage([], query.Page, query.Limit, 0, new(0, 0, 0, 0, 0, 0, 0, 0));

        var keys = allTeachers.Select(teacher => teacher.Key).ToArray();
        var page = allTeachers
            .OrderBy(teacher => teacher.Name, SpanishNameComparer)
            .ThenBy(teacher => teacher.Key, StringComparer.OrdinalIgnoreCase)
            .Skip((int)Offset(query)).Take(query.Limit)
            .ToList();

        var optionalTypes = DeliveryScheduleService.AlwaysOptionalFormatKeys.Select(ToReportType).OfType<string>().ToArray();
        var counts = await FilterDeliverables(query).Where(item => keys.Contains(item.TeacherKey))
            .GroupBy(item => item.TeacherKey)
            .Select(group => new
            {
                Key = group.Key,
                Total = group.Count(),
                Pending = group.Count(item => item.Status == "Pending"),
                PendingRequired = group.Count(item => item.Status == "Pending" && !optionalTypes.Contains(item.ReportType)),
                OnTime = group.Count(item => item.Status == "OnTime"),
                Late = group.Count(item => item.Status == "Late"),
                Delay = group.Sum(item => item.DelayDays)
            })
            .ToDictionaryAsync(item => item.Key, cancellationToken);

        var rows = page.Select(teacher =>
        {
            var count = counts.GetValueOrDefault(teacher.Key);
            var totalRow = count?.Total ?? 0;
            var pendingRow = count?.Pending ?? 0;
            var pendingReqRow = count?.PendingRequired ?? 0;
            var pendingOptRow = pendingRow - pendingReqRow;
            return new TeacherComplianceSummary(teacher.Key, teacher.Name, totalRow, totalRow - pendingOptRow,
                pendingRow, pendingReqRow, pendingOptRow, count?.OnTime ?? 0, count?.Late ?? 0, count?.Delay ?? 0);
        }).ToArray();

        var sumTotal = counts.Values.Sum(count => count.Total);
        var sumPending = counts.Values.Sum(count => count.Pending);
        var sumPendingRequired = counts.Values.Sum(count => count.PendingRequired);
        var sumPendingOptional = sumPending - sumPendingRequired;
        var totals = new ComplianceSummaryTotals(sumTotal, sumTotal - sumPendingOptional,
            sumPending, sumPendingRequired, sumPendingOptional,
            counts.Values.Sum(count => count.OnTime), counts.Values.Sum(count => count.Late),
            counts.Values.Sum(count => count.Delay));
        return new ComplianceSummaryPage(rows, query.Page, query.Limit, total, totals);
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

        var tasks = await schedule.AddDeliveryContextAsync(query.PeriodoId, page, cancellationToken);
        return new DeliverableListPage(tasks, query.Page, query.Limit, total);
    }

    public async Task<DeliverableFormTask?> GetTaskAsync(Guid id, string? teacherKey, CancellationToken cancellationToken)
    {
        var item = await FindTask(id, teacherKey).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return null;

        var result = await ToTaskAsync(item, cancellationToken);
        return teacherKey is not null && item.Status == "Pending"
            ? result with { BlockingReport = await schedule.GetBlockingReportAsync(item, cancellationToken) }
            : result;
    }

    public async Task<DeliverableSaveResult> SaveTaskAsync(Guid id, string teacherKey, string email,
        string ip, SaveDeliverableRequest request, CancellationToken cancellationToken, IReadOnlyList<IFormFile>? files = null)
    {
        var item = await FindTask(id, teacherKey).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return new(DeliverableSaveOutcome.NotFound);

        if (item.Status == "Pending"
            && await schedule.GetBlockingReportAsync(item, cancellationToken) is { } blocker)
            return new(DeliverableSaveOutcome.Blocked, BlockingReport: blocker);

        var existingPayload = item.FormPayload;
        var newPayload = item.ReportType is FollowUpWorkbook.MonthlyReportType or FollowUpWorkbook.FinalReportType
            ? FollowUpWorkbook.Merge(item.ReportType, existingPayload, request)
            : ValidateSingleForm(item.ReportType, request);
        if (newPayload is null)
            return new(DeliverableSaveOutcome.Invalid);

        IReadOnlyList<TutoringDeliverablePhoto> uploads = [];
        if (files is { Count: > 0 })
        {
            if (item.ReportType != FollowUpWorkbook.FinalReportType || request.TabKey != PhotoEvidenceService.TabKey)
                return new(DeliverableSaveOutcome.Invalid);

            var prepared = await PhotoEvidenceService.PrepareAsync(id, files, email, ip, cancellationToken);
            if (prepared.Error is { } uploadError)
                return new(uploadError);
            uploads = prepared.Photos;
        }

        if (item.Status != "Pending")
        {
            if (request.Submit && JsonElement.DeepEquals(existingPayload, newPayload.Value)
                && await photoEvidence.IncludesAsync(id, uploads, cancellationToken))
                return new(DeliverableSaveOutcome.Saved, await ToTaskAsync(item, cancellationToken));
            return new(DeliverableSaveOutcome.Conflict);
        }

        TutoringDeliverablePhoto[] newPhotos = [];
        if (uploads.Count > 0)
        {
            var hashes = await photoEvidence.ReadHashesAsync(id, cancellationToken);
            newPhotos = uploads.Where(photo => !hashes.Contains(photo.ContentHash)).ToArray();
            if (hashes.Count + newPhotos.Length > PhotoEvidenceService.MaxPhotoCount)
                return new(DeliverableSaveOutcome.EvidenceCount);
        }

        if (!request.Submit && newPhotos.Length == 0 && JsonElement.DeepEquals(existingPayload, newPayload.Value))
            return new(DeliverableSaveOutcome.Saved, await ToTaskAsync(item, cancellationToken));

        if (newPhotos.Length > 0)
        {
            photoEvidence.Add(newPhotos);
            tutoring.Entry(item).Property(task => task.UpdatedBy).IsModified = true;
        }

        item.FormPayload = newPayload.Value;
        item.UpdatedBy = email;
        item.UpdatedIp = ip;
        if (request.Submit)
        {
            var submittedDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), CampusTimeZone).DateTime);
            var deadline = await schedule.GetDeadlineAsync(item, cancellationToken);
            item.DelayDays = deadline is { } due ? Math.Max(0, submittedDate.DayNumber - due.DayNumber) : 0;
            item.Status = item.DelayDays > 0 ? "Late" : "OnTime";
        }

        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException || error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_deliverable_photo_evidence_content" })
        {
            var current = await FindTask(id, teacherKey).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (current is null)
                return new(DeliverableSaveOutcome.NotFound);

            var sameAction = request.Submit ? current.Status is "OnTime" or "Late" : current.Status == "Pending";
            if (!sameAction || !JsonElement.DeepEquals(current.FormPayload, newPayload.Value)
                || !await photoEvidence.IncludesAsync(id, uploads, cancellationToken))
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

        if (!await tutoring.Users.AsNoTracking().AnyAsync(user => user.DocenteClave == key && user.IsActive, cancellationToken)
            || !await tutoring.AcademicPeriods.AsNoTracking().AnyAsync(period => !period.IsDeleted && period.Id == request.PeriodoId, cancellationToken))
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
        var teacherName = await tutoring.Users.AsNoTracking()
            .Where(user => user.DocenteClave == item.TeacherKey)
            .Select(user => user.Name)
            .SingleOrDefaultAsync(cancellationToken);
        var prefilledData = new Dictionary<string, string>();
        if (teacherName is not null)
            prefilledData["docente_nombre"] = teacherName;

        var period = await tutoring.AcademicPeriods.AsNoTracking()
            .Where(period => !period.IsDeleted && period.Id == item.PeriodId)
            .Select(period => period.Label).SingleOrDefaultAsync(cancellationToken);
        if (period is not null)
            prefilledData["periodo"] = period;

        var (roster, subjects) = await groupAssignments.ApplyPrefillAsync(item.PeriodId, item.TeacherKey, prefilledData, cancellationToken);
        var formatKey = DeliveryScheduleService.FormatKey(item.ReportType);
        var deliveryReport = DeliveryScheduleService.ResolveReportContext(item.PeriodId, period, formatKey, item.ReportingMonth);

        return new DeliverableFormTask(item.Id, item.TeacherKey, item.PeriodId, item.ReportingMonth, item.Status,
            item.DelayDays, item.UpdatedAt, prefilledData, item.FormPayload, item.ReviewedAt, formatKey)
        {
            DeliveryReport = deliveryReport,
            GroupStudents = roster,
            GroupSubjects = subjects,
            PhotoEvidence = item.ReportType == FollowUpWorkbook.FinalReportType
                ? await photoEvidence.ListAsync(item.Id, cancellationToken)
                : []
        };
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

    internal static string? ToReportType(string? formatKey) => formatKey switch
    {
        "SeguimientoMensual" => FollowUpWorkbook.MonthlyReportType,
        "SeguimientoFinal" => FollowUpWorkbook.FinalReportType,
        "PlanTrabajo" or "DiagnosticoInicial" or "Anexo14" or "Anexo15" or "Anexo19AMensual"
            => formatKey,
        _ => null
    };
}
