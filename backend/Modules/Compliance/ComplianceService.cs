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

        var rawDeliverables = await FilterDeliverables(query, includeStatusFilter: false)
            .Where(item => keys.Contains(item.TeacherKey))
            .Select(item => new
            {
                item.Id, item.TeacherKey, item.PeriodId, item.ReportType, item.ReportingMonth,
                item.Status, item.DelayDays, item.UpdatedAt, item.ReviewedAt
            })
            .ToListAsync(cancellationToken);

        var itemsWithContext = await schedule.AddDeliveryContextAsync(
            query.PeriodoId,
            rawDeliverables.Select(item => new DeliverableListItem(
                item.Id, item.TeacherKey, item.PeriodId,
                DeliveryScheduleService.FormatKey(item.ReportType),
                item.ReportingMonth, item.Status, item.DelayDays, item.UpdatedAt, item.ReviewedAt)).ToList(),
            cancellationToken);

        IEnumerable<DeliverableListItem> scopedItems = itemsWithContext;
        if (query.Status is { } statusFilter)
        {
            scopedItems = statusFilter switch
            {
                "Late" => scopedItems.Where(item => item.Status == "Late" || (item.Status == "Pending" && item.DelayDays > 0)),
                "Pending" => scopedItems.Where(item => item.Status == "Pending"),
                _ => scopedItems.Where(item => item.Status == statusFilter)
            };
        }

        var counts = scopedItems
            .GroupBy(item => item.DocenteClave)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var list = group.ToArray();
                    var totalCount = list.Length;
                    var pending = list.Count(item => item.Status == "Pending");
                    var pendingReq = list.Count(item => item.Status == "Pending"
                        && !DeliveryScheduleService.AlwaysOptionalFormatKeys.Contains(item.FormatKey)
                        && item.DeliveryReport?.Optional != true);
                    var onTime = list.Count(item => item.Status == "OnTime");
                    var late = list.Count(item => item.Status == "Late" || (item.Status == "Pending" && item.DelayDays > 0));
                    var delay = list.Sum(item => item.DelayDays);
                    return new { Total = totalCount, Pending = pending, PendingRequired = pendingReq, OnTime = onTime, Late = late, Delay = delay };
                });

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
        var rawPage = await deliverables.OrderBy(item => item.ReportingMonth)
            .ThenBy(item => item.ReportType).ThenBy(item => item.Id)
            .Skip((int)Offset(query)).Take(query.Limit)
            .Select(item => new
            {
                item.Id, item.TeacherKey, item.PeriodId, item.ReportType, item.ReportingMonth,
                item.Status, item.DelayDays, item.UpdatedAt, item.ReviewedAt,
                item.VerifiedAt, item.VerifiedBy, item.VerificationNotes,
                item.CoordinatorSignedAt, item.CoordinatorSignedBy, item.FormPayload
            })
            .ToListAsync(cancellationToken);

        var page = rawPage.Select(item => new DeliverableListItem(item.Id, item.TeacherKey, item.PeriodId,
                item.ReportType == "Asistencia" ? "SeguimientoMensual"
                    : item.ReportType == "Anexo19Final" ? "SeguimientoFinal" : item.ReportType,
                item.ReportingMonth, item.Status, item.DelayDays, item.UpdatedAt, item.ReviewedAt)
            {
                DelayLabel = ComplianceDelayFormatter.Format(item.DelayDays),
                HasCapture = item.Status is "OnTime" or "Late" || !IsPayloadEmpty(item.FormPayload),
                VerifiedAt = item.VerifiedAt,
                VerifiedBy = item.VerifiedBy,
                VerificationNotes = item.VerificationNotes,
                CoordinatorSignedAt = item.CoordinatorSignedAt,
                CoordinatorSignedBy = item.CoordinatorSignedBy
            })
            .ToList();

        var tasks = await schedule.AddDeliveryContextAsync(query.PeriodoId, page, cancellationToken);
        return new DeliverableListPage(tasks, query.Page, query.Limit, total);
    }

    public async Task<DeliverableFormTask?> GetTaskAsync(Guid id, string? teacherKey, CancellationToken cancellationToken)
    {
        var item = await FindTask(id, teacherKey).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return null;

        return await ToTaskAsync(item, cancellationToken);
    }

    public async Task<DeliverableSaveResult> SaveTaskAsync(Guid id, string teacherKey, string email,
        string ip, SaveDeliverableRequest request, CancellationToken cancellationToken, IReadOnlyList<IFormFile>? files = null)
    {
        var item = await FindTask(id, teacherKey).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return new(DeliverableSaveOutcome.NotFound);

        // Sin bloqueo secuencial: el tutor puede trabajar y entregar reportes posteriores aunque tenga previos pendientes.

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
        if (request.Submit && item.ReportType == "Anexo14")
        {
            var hasTutorSignature = await tutoring.Users.AsNoTracking()
                .AnyAsync(u => u.DocenteClave == teacherKey && u.IsActive && u.SignatureImage != null, cancellationToken);
            if (!hasTutorSignature)
                return new(DeliverableSaveOutcome.SignatureRequired);
        }

        if (request.Submit)
        {
            var submittedDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), CampusTimeZone).DateTime);
            var deadline = await schedule.GetDeadlineAsync(item, cancellationToken);
            // 5 días naturales de tolerancia sobre la fecha límite asignada por Coordinación
            var graceDeadline = deadline?.AddDays(ComplianceDelayFormatter.GraceToleranceDays);
            item.DelayDays = graceDeadline is { } due ? Math.Max(0, submittedDate.DayNumber - due.DayNumber) : 0;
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

    public async Task<AssignReportDeliverablesResponse?> AssignReportDeliverablesAsync(
        AssignReportDeliverablesRequest request, string email, string ip, CancellationToken cancellationToken)
    {
        var options = await schedule.GetFormatOptionsAsync(request.PeriodoId, request.EntregaNumero, cancellationToken);
        if (options is null || options.Count == 0 || string.IsNullOrWhiteSpace(request.DocenteClave))
            return null;

        var assignedCount = 0;
        var existingCount = 0;
        var tasks = new List<DeliverableFormTask>();

        foreach (var opt in options)
        {
            var result = await AssignDeliverableAsync(
                new AssignDeliverableRequest(request.DocenteClave, request.PeriodoId, (short)opt.ReportingMonth, opt.FormatKey),
                email, ip, cancellationToken);
            if (result.Outcome == DeliverableAssignmentOutcome.Created && result.Task is not null)
            {
                assignedCount++;
                tasks.Add(result.Task);
            }
            else if (result.Outcome == DeliverableAssignmentOutcome.Existing && result.Task is not null)
            {
                existingCount++;
                tasks.Add(result.Task);
            }
        }

        return new AssignReportDeliverablesResponse(assignedCount, existingCount, tasks);
    }

    public async Task<DeliverableUnassignOutcome> UnassignDeliverableAsync(
        Guid id, string email, string ip, CancellationToken cancellationToken)
    {
        var item = await FindTask(id, null).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return DeliverableUnassignOutcome.NotFound;

        if (item.Status != "Pending"
            || item.ReviewedAt is not null
            || item.CoordinatorSignedAt is not null
            || !IsPayloadEmpty(item.FormPayload))
        {
            return DeliverableUnassignOutcome.Conflict;
        }

        item.IsDeleted = true;
        item.DeletedAt = clock.GetUtcNow();
        item.DeletedBy = email;
        item.DeletedIp = ip;
        item.UpdatedBy = email;
        item.UpdatedIp = ip;
        await tutoring.SaveChangesAsync(cancellationToken);
        return DeliverableUnassignOutcome.Deleted;
    }

    private async Task<DeliverableAssignmentResult> ExistingAssignmentAsync(
        TutoringDeliverable item, short month, CancellationToken cancellationToken) =>
        item.ReportingMonth == month
            ? new(DeliverableAssignmentOutcome.Existing, await ToTaskAsync(item, cancellationToken))
            : new(DeliverableAssignmentOutcome.Conflict);

    public async Task<DeliverableSaveResult> VerifyTaskAsync(
        Guid id, string email, string ip, string? notes, CancellationToken cancellationToken)
    {
        var item = await FindTask(id, null).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return new(DeliverableSaveOutcome.NotFound);
        if (item.Status == "Pending")
            return new(DeliverableSaveOutcome.Conflict);

        var now = clock.GetUtcNow();
        var trimmedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        item.VerifiedAt ??= now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        item.VerifiedBy = email;
        item.VerifiedIp = ip;
        if (trimmedNotes is not null)
            item.VerificationNotes = trimmedNotes.Length > 500 ? trimmedNotes[..500] : trimmedNotes;
        item.UpdatedBy = email;
        item.UpdatedIp = ip;

        await tutoring.SaveChangesAsync(cancellationToken);
        return new(DeliverableSaveOutcome.Saved, await ToTaskAsync(item, cancellationToken));
    }

    public async Task<DeliverableSaveResult> ReviewTaskAsync(
        Guid id, string email, string ip, CancellationToken cancellationToken)
    {
        var item = await FindTask(id, null).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
            return new(DeliverableSaveOutcome.NotFound);
        if (item.Status == "Pending")
            return new(DeliverableSaveOutcome.Conflict);

        if (item.ReviewedAt is null || item.CoordinatorSignedAt is null)
        {
            var now = clock.GetUtcNow();
            var stamped = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
            item.ReviewedAt ??= stamped;
            item.ReviewedBy ??= email;
            item.ReviewedIp ??= ip;
            item.CoordinatorSignedAt ??= stamped;
            item.CoordinatorSignedBy = email;
            item.CoordinatorSignedIp = ip;
            item.UpdatedBy = email;
            item.UpdatedIp = ip;
            try
            {
                await tutoring.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                var current = await FindTask(id, null).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
                if (current is null)
                    return new(DeliverableSaveOutcome.NotFound);
                if (current.ReviewedAt is null && current.CoordinatorSignedAt is null)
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
        var teacherRow = await tutoring.Users.AsNoTracking()
            .Where(user => user.DocenteClave == item.TeacherKey)
            .Select(user => new { user.Name, user.SignatureImage, user.SignatureContentType })
            .SingleOrDefaultAsync(cancellationToken);
        var prefilledData = new Dictionary<string, string>();
        if (teacherRow?.Name is not null)
            prefilledData["docente_nombre"] = teacherRow.Name;

        var coordEmail = item.CoordinatorSignedBy ?? item.ReviewedBy;
        var coordRow = !string.IsNullOrWhiteSpace(coordEmail)
            ? await tutoring.Users.AsNoTracking()
                .Where(user => user.Email == coordEmail)
                .Select(user => new { user.Name, user.SignatureImage, user.SignatureContentType })
                .FirstOrDefaultAsync(cancellationToken)
            : await tutoring.Users.AsNoTracking()
                .Where(user => user.Role == "Admin" && user.IsActive && user.SignatureImage != null)
                .OrderBy(user => user.CreatedAt)
                .Select(user => new { user.Name, user.SignatureImage, user.SignatureContentType })
                .FirstOrDefaultAsync(cancellationToken);

        var period = await tutoring.AcademicPeriods.AsNoTracking()
            .Where(period => !period.IsDeleted && period.Id == item.PeriodId)
            .Select(period => period.Label).SingleOrDefaultAsync(cancellationToken);
        if (period is not null)
            prefilledData["periodo"] = period;

        var (roster, subjects) = await groupAssignments.ApplyPrefillAsync(item.PeriodId, item.TeacherKey, prefilledData, cancellationToken);
        var formatKey = DeliveryScheduleService.FormatKey(item.ReportType);
        var deliveryReport = DeliveryScheduleService.ResolveReportContext(item.PeriodId, period, formatKey, item.ReportingMonth);

        var dueDate = await schedule.GetDeadlineAsync(item, cancellationToken);
        var graceDate = dueDate?.AddDays(ComplianceDelayFormatter.GraceToleranceDays);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), CampusTimeZone).DateTime);
        var effectiveDelay = item.Status == "Pending" && graceDate is { } g && today > g
            ? today.DayNumber - g.DayNumber
            : item.DelayDays;
        var refDate = item.Status == "Pending"
            ? today
            : (item.UpdatedAt is { } upd ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(upd, CampusTimeZone).DateTime) : today);
        var rawTotalDelay = dueDate is { } d
            ? Math.Max(effectiveDelay, Math.Max(0, refDate.DayNumber - d.DayNumber))
            : effectiveDelay;

        // Cada corte mensual inicia limpio sin arrastrar capturas/incidencias/asistencias de meses anteriores
        var effectivePayload = item.FormPayload;
        short? carriedOverFromMonth = null;

        var tutorSigUrl = ToDataUrl(teacherRow?.SignatureImage, teacherRow?.SignatureContentType);
        var coordSigUrl = item.CoordinatorSignedAt is not null
            ? ToDataUrl(coordRow?.SignatureImage, coordRow?.SignatureContentType)
            : null;

        return new DeliverableFormTask(item.Id, item.TeacherKey, item.PeriodId, item.ReportingMonth, item.Status,
            effectiveDelay, item.UpdatedAt, prefilledData, effectivePayload, item.ReviewedAt, formatKey)
        {
            DeliveryReport = deliveryReport,
            DueDate = dueDate,
            GraceDeadlineDate = graceDate,
            ToleranceDays = ComplianceDelayFormatter.GraceToleranceDays,
            TotalDelayDays = rawTotalDelay,
            DelayLabel = ComplianceDelayFormatter.Format(effectiveDelay),
            CarriedOverFromMonth = carriedOverFromMonth,
            VerifiedAt = item.VerifiedAt,
            VerifiedBy = item.VerifiedBy,
            VerificationNotes = item.VerificationNotes,
            CoordinatorSignedAt = item.CoordinatorSignedAt,
            CoordinatorSignedBy = item.CoordinatorSignedBy,
            HasTutorDigitalSignature = tutorSigUrl is not null,
            HasCoordinatorDigitalSignature = coordSigUrl is not null,
            TutorDigitalSignatureDataUrl = tutorSigUrl,
            CoordinatorDigitalSignatureDataUrl = coordSigUrl,
            CoordinatorSignerName = coordRow?.Name,
            GroupStudents = roster,
            GroupSubjects = subjects,
            SuggestedIndividualSessions = item.ReportType == FollowUpWorkbook.MonthlyReportType
                ? await LoadSuggestedIndividualSessionsAsync(item.TeacherKey, item.PeriodId, item.ReportingMonth, roster, cancellationToken)
                : [],
            PhotoEvidence = item.ReportType == FollowUpWorkbook.FinalReportType
                ? await photoEvidence.ListAsync(item.Id, cancellationToken)
                : []
        };
    }

    private async Task<IReadOnlyList<SuggestedIndividualSession>> LoadSuggestedIndividualSessionsAsync(
        string teacherKey, int periodId, short reportingMonth,
        IReadOnlyList<GroupStudentItem> roster, CancellationToken cancellationToken)
    {
        var results = new List<SuggestedIndividualSession>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var byName = roster.ToDictionary(s => s.FullName.Trim(), s => s.ControlNumber, SpanishNameComparer);
        var byCtrl = roster.ToDictionary(s => s.ControlNumber.Trim(), s => s.FullName, StringComparer.OrdinalIgnoreCase);

        void TryAdd(string matricula, string studentName, string date, string reason, string area, bool referred, string source)
        {
            var ctrl = matricula.Trim();
            var name = studentName.Trim();
            if (string.IsNullOrWhiteSpace(ctrl) && !string.IsNullOrWhiteSpace(name) && byName.TryGetValue(name, out var foundCtrl))
                ctrl = foundCtrl;
            if (string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(ctrl) && byCtrl.TryGetValue(ctrl, out var foundName))
                name = foundName;
            if (string.IsNullOrWhiteSpace(ctrl) && string.IsNullOrWhiteSpace(name))
                return;
            var key = $"{ctrl}|{name}|{source}";
            if (!seen.Add(key))
                return;
            results.Add(new SuggestedIndividualSession(ctrl, name, date, reason.Trim(), area.Trim(), referred, source));
        }

        var siblingDeliverables = await tutoring.Deliverables.AsNoTracking()
            .Where(d => !d.IsDeleted && d.TeacherKey == teacherKey && d.PeriodId == periodId
                && d.ReportingMonth == reportingMonth
                && (d.ReportType == "Anexo19AMensual" || d.ReportType == "Anexo14"))
            .Select(d => new { d.ReportType, d.FormPayload, d.UpdatedAt })
            .ToListAsync(cancellationToken);

        foreach (var d in siblingDeliverables)
        {
            if (d.FormPayload.ValueKind != JsonValueKind.Object)
                continue;
            var fallbackDate = (d.UpdatedAt?.Date ?? DateTime.UtcNow.Date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var reportDate = d.FormPayload.TryGetProperty("reportDate", out var rd) && rd.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(rd.GetString())
                ? rd.GetString()!
                : fallbackDate;

            if (d.ReportType == "Anexo19AMensual"
                && d.FormPayload.TryGetProperty("students", out var stu19) && stu19.ValueKind == JsonValueKind.Array)
            {
                foreach (var row in stu19.EnumerateArray())
                {
                    if (row.ValueKind != JsonValueKind.Object) continue;
                    var sName = row.TryGetProperty("studentName", out var sn) && sn.ValueKind == JsonValueKind.String ? sn.GetString() ?? "" : "";
                    var indCount = FollowUpWorkbook.TryCount(row, "individualTutoringCount", out var ic) ? ic : 0;
                    var refCount = FollowUpWorkbook.TryCount(row, "referredCount", out var rc) ? rc : 0;
                    var refArea = row.TryGetProperty("referredArea", out var ra) && ra.ValueKind == JsonValueKind.String ? ra.GetString() ?? "" : "";
                    if (indCount > 0 || refCount > 0)
                    {
                        var reason = refCount > 0
                            ? $"Atención individual ({indCount}) y canalización ({refCount}) registrada en Anexo 19-A."
                            : $"Sesión individual ({indCount}) registrada en Anexo 19-A.";
                        TryAdd("", sName, reportDate, reason, refArea, refCount > 0, "Anexo 19-A");
                    }
                }
            }
            else if (d.ReportType == "Anexo14"
                && d.FormPayload.TryGetProperty("students", out var stu14) && stu14.ValueKind == JsonValueKind.Array)
            {
                foreach (var row in stu14.EnumerateArray())
                {
                    if (row.ValueKind != JsonValueKind.Object) continue;
                    var ctrl = row.TryGetProperty("controlNumber", out var cn) && cn.ValueKind == JsonValueKind.String ? cn.GetString() ?? "" : "";
                    var sName = row.TryGetProperty("studentName", out var sn) && sn.ValueKind == JsonValueKind.String ? sn.GetString() ?? "" : "";
                    var obs = row.TryGetProperty("observations", out var ob) && ob.ValueKind == JsonValueKind.String ? ob.GetString() ?? "" : "";
                    var hasPsychOrEcon = false;
                    var hasAnyInc = false;
                    if (row.TryGetProperty("incidencesBySubject", out var incObj) && incObj.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in incObj.EnumerateObject())
                        {
                            if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                            foreach (var codeEl in prop.Value.EnumerateArray())
                            {
                                if (codeEl.ValueKind == JsonValueKind.Number && codeEl.TryGetInt32(out var code))
                                {
                                    hasAnyInc = true;
                                    if (code is 5 or 6) hasPsychOrEcon = true;
                                }
                            }
                        }
                    }
                    if (hasAnyInc || !string.IsNullOrWhiteSpace(obs))
                    {
                        var reason = !string.IsNullOrWhiteSpace(obs) ? obs : "Incidencia académica detectada en Anexo 14.";
                        TryAdd(ctrl, sName, reportDate, reason, hasPsychOrEcon ? "Psicología" : "", hasPsychOrEcon, "Anexo 14");
                    }
                }
            }
        }

        var referrals = await tutoring.Referrals.AsNoTracking()
            .Where(r => !r.IsDeleted && r.TutorKey == teacherKey && r.PeriodId == periodId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new { r.EnrollmentNumber, r.SupportArea, r.ReferralReason, r.CreatedAt })
            .ToListAsync(cancellationToken);

        foreach (var r in referrals)
        {
            var localDate = TimeZoneInfo.ConvertTime(r.CreatedAt, CampusTimeZone).Date;
            if (localDate.Month != reportingMonth)
                continue;
            TryAdd(r.EnrollmentNumber, "", localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.ReferralReason, r.SupportArea, true, "Canalizaciones");
        }

        return results;
    }

    private static string? ToDataUrl(byte[]? bytes, string? contentType) =>
        bytes is { Length: > 0 } && !string.IsNullOrWhiteSpace(contentType)
            ? $"data:{contentType};base64,{Convert.ToBase64String(bytes)}"
            : null;

    private static bool IsPayloadEmpty(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object) return true;
        var props = payload.EnumerateObject().ToArray();
        if (props.Length == 0) return true;
        if (props.Length == 1 && props[0].Name == "tabs" && props[0].Value.ValueKind == JsonValueKind.Object)
            return !props[0].Value.EnumerateObject().Any();
        return false;
    }

    private static JsonElement StripSignaturesForCarryOver(JsonElement source)
    {
        if (source.ValueKind != JsonValueKind.Object) return source;
        var dict = new Dictionary<string, JsonElement>();
        foreach (var prop in source.EnumerateObject())
        {
            if (prop.Name is "tutorSignatureConfirmed" or "tutorSignedAt")
                continue;
            if (prop.Name == "tabs" && prop.Value.ValueKind == JsonValueKind.Object)
            {
                var tabsDict = new Dictionary<string, JsonElement>();
                foreach (var tab in prop.Value.EnumerateObject())
                {
                    if (tab.Value.ValueKind != JsonValueKind.Object)
                    {
                        tabsDict[tab.Name] = tab.Value;
                        continue;
                    }
                    var inner = new Dictionary<string, JsonElement>();
                    foreach (var field in tab.Value.EnumerateObject())
                    {
                        if (field.Name == "signature") continue;
                        inner[field.Name] = field.Value;
                    }
                    tabsDict[tab.Name] = JsonSerializer.SerializeToElement(inner);
                }
                dict["tabs"] = JsonSerializer.SerializeToElement(tabsDict);
            }
            else
            {
                dict[prop.Name] = prop.Value;
            }
        }
        return JsonSerializer.SerializeToElement(dict);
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

    private IQueryable<TutoringDeliverable> FilterDeliverables(ComplianceSummaryQuery query, bool includeStatusFilter = true)
    {
        var deliverables = tutoring.Deliverables.AsNoTracking().Where(item =>
            !item.IsDeleted && item.PeriodId == query.PeriodoId);

        if (query.Month is { } month)
            deliverables = deliverables.Where(item => item.ReportingMonth == month);

        if (ToReportType(query.FormatKey) is { } reportType)
            deliverables = deliverables.Where(item => item.ReportType == reportType);

        if (includeStatusFilter && query.Status is { } status)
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
