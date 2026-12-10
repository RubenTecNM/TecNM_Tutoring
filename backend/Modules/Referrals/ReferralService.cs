using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Referrals;

public sealed class ReferralService(TecNMDbContext tutoring, ReferralDirectory directory)
{
    private const string Duplicate = "Ya existe una canalización activa para este alumno, área y periodo.";
    private const string Changed = "La canalización cambió. Actualiza el listado e intenta nuevamente.";
    private const string ReadOnly = "La canalización ya fue recibida y no se puede editar ni cancelar.";

    public Task<int> CountUnreadAsync(CancellationToken cancellationToken) =>
        tutoring.Referrals.CountAsync(item => !item.IsDeleted && (item.Status == "Sent" || item.Status == "Unread"),
            cancellationToken);

    public async Task<IReadOnlyList<ReferralResponse>?> ListAsync(
        ReferralFilters filters, string? owner, CancellationToken cancellationToken)
    {
        if (filters.PeriodoId is < 1 || (filters.SupportArea is not null && !IsArea(filters.SupportArea))
            || (filters.ReferralReason is not null && !IsReason(filters.ReferralReason))
            || (filters.Status is not null && !IsStatus(filters.Status)))
            return null;

        var records = tutoring.Referrals.AsNoTracking().Where(item => !item.IsDeleted);
        var tutor = owner ?? filters.TutorClave?.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(tutor))
            records = records.Where(item => item.TutorKey == tutor);
        if (filters.PeriodoId is { } period)
            records = records.Where(item => item.PeriodId == period);
        if (filters.SupportArea is { } area)
            records = records.Where(item => item.SupportArea == area);
        if (filters.ReferralReason is { } reason)
            records = records.Where(item => item.ReferralReason == reason);
        if (filters.Status is { } status)
            records = records.Where(item => item.Status == status);

        var items = await records.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);
        return await ToResponsesAsync(items, cancellationToken);
    }

    public async Task<ReferralResult> CreateAsync(ReferralRequest request, ReferralActor actor,
        CancellationToken cancellationToken)
    {
        if (request.RequestId is not { } requestId || requestId == Guid.Empty || request.PeriodoId is not > 0)
            return Invalid("Falta el periodo o el identificador de la solicitud.");

        var replay = FindRequest(actor.TeacherKey!, requestId);
        var existing = await replay.SingleOrDefaultAsync(cancellationToken);
        if (existing is not null)
            return await RespondAsync(existing, ReferralOutcome.Saved, cancellationToken);

        var enrollment = ReferralDirectory.NormalizeEnrollment(request.Matricula);
        var error = await ValidateCaptureAsync(request, enrollment, cancellationToken);
        if (error is not null)
            return Invalid(error);
        if (!await tutoring.AcademicPeriods.AsNoTracking().AnyAsync(item => !item.IsDeleted && item.Id == request.PeriodoId.Value, cancellationToken))
            return Invalid("El periodo seleccionado no existe.");
        if (!await tutoring.Users.AsNoTracking().AnyAsync(item => item.DocenteClave == actor.TeacherKey && item.IsActive, cancellationToken))
            return Invalid("La cuenta no está vinculada a un docente activo.");

        var referral = new TutoringReferral
        {
            Id = Guid.NewGuid(), RequestId = requestId, PeriodId = request.PeriodoId.Value,
            EnrollmentNumber = enrollment!, TutorKey = actor.TeacherKey!, CreatedBy = actor.Email,
            CreatedIp = actor.Ip, DetectionSource = request.DetectionSource!, SupportArea = request.SupportArea!,
            ReferralReason = request.ReferralReason!, Status = "Sent"
        };
        ApplyCapture(referral, request, enrollment!);
        tutoring.Referrals.Add(referral);
        var result = await SaveAsync(cancellationToken);
        if (result?.Outcome == ReferralOutcome.Conflict)
        {
            existing = await replay.SingleOrDefaultAsync(cancellationToken);
            if (existing is not null)
                return await RespondAsync(existing, ReferralOutcome.Saved, cancellationToken);
        }
        return result ?? await RespondAsync(referral, ReferralOutcome.Created, cancellationToken);
    }

    public async Task<ReferralResult> UpdateAsync(Guid id, ReferralRequest request, ReferralActor actor,
        CancellationToken cancellationToken)
    {
        var item = await tutoring.Referrals.SingleOrDefaultAsync(referral => referral.Id == id
            && referral.TutorKey == actor.TeacherKey && !referral.IsDeleted, cancellationToken);
        if (item is null)
            return new(ReferralOutcome.NotFound);
        if (!IsNew(item.Status))
            return Conflict(ReadOnly);

        var enrollment = ReferralDirectory.NormalizeEnrollment(request.Matricula);
        var error = await ValidateCaptureAsync(request, enrollment, cancellationToken);
        if (error is not null)
            return Invalid(error);

        ApplyCapture(item, request, enrollment!);
        if (!tutoring.Entry(item).Properties.Any(property => property.IsModified))
            return await RespondAsync(item, ReferralOutcome.Saved, cancellationToken);

        SetUpdated(item, actor);
        return await SaveAsync(cancellationToken) ?? await RespondAsync(item, ReferralOutcome.Saved, cancellationToken);
    }

    public async Task<ReferralResult> CancelAsync(Guid id, ReferralActor actor, CancellationToken cancellationToken)
    {
        var item = await tutoring.Referrals.SingleOrDefaultAsync(referral => referral.Id == id
            && referral.TutorKey == actor.TeacherKey, cancellationToken);
        if (item is null)
            return new(ReferralOutcome.NotFound);
        if (item.IsDeleted)
            return new(ReferralOutcome.Saved);
        if (!IsNew(item.Status))
            return Conflict(ReadOnly);

        item.IsDeleted = true;
        item.DeletedAt = DateTimeOffset.UtcNow;
        item.DeletedBy = actor.Email;
        item.DeletedIp = actor.Ip;
        SetUpdated(item, actor);
        var result = await SaveAsync(cancellationToken);
        if (result?.Outcome == ReferralOutcome.Conflict && await tutoring.Referrals.AsNoTracking()
            .AnyAsync(referral => referral.Id == id && referral.IsDeleted, cancellationToken))
            return new(ReferralOutcome.Saved);
        return result ?? new(ReferralOutcome.Saved);
    }

    public async Task<ReferralResult> UpdateStatusAsync(Guid id, ReferralStatusRequest request, ReferralActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsStatus(request.Status) || (request.ExpectedStatus is not null && !IsStatus(request.ExpectedStatus))
            || request.CoordinatorNotes?.Length > 4000 || (request.OnlyIfNew && request.Status != "Read"))
            return Invalid("El estatus o las notas de seguimiento no son válidos.");

        var item = await tutoring.Referrals.SingleOrDefaultAsync(referral => referral.Id == id && !referral.IsDeleted,
            cancellationToken);
        if (item is null)
            return new(ReferralOutcome.NotFound);

        var notes = request.OnlyIfNew ? item.CoordinatorNotes : Clean(request.CoordinatorNotes);
        if ((request.OnlyIfNew && !IsNew(item.Status)) || (item.Status == request.Status && item.CoordinatorNotes == notes))
            return await RespondAsync(item, ReferralOutcome.Saved, cancellationToken);
        if (request.ExpectedStatus is not null && item.Status != request.ExpectedStatus)
            return Conflict(Changed);

        item.Status = request.Status!;
        item.CoordinatorNotes = notes;
        SetUpdated(item, actor);
        var result = await SaveAsync(cancellationToken);
        if (result?.Outcome == ReferralOutcome.Conflict)
        {
            var current = await tutoring.Referrals.AsNoTracking().SingleOrDefaultAsync(referral => referral.Id == id
                && !referral.IsDeleted, cancellationToken);
            if (current is null)
                return new(ReferralOutcome.NotFound);
            if ((request.OnlyIfNew && !IsNew(current.Status))
                || (current.Status == request.Status && current.CoordinatorNotes == notes))
                return await RespondAsync(current, ReferralOutcome.Saved, cancellationToken);
        }
        return result ?? await RespondAsync(item, ReferralOutcome.Saved, cancellationToken);
    }

    private IQueryable<TutoringReferral> FindRequest(string tutor, Guid requestId) =>
        tutoring.Referrals.AsNoTracking().Where(referral => referral.TutorKey == tutor && referral.RequestId == requestId);

    private async Task<string?> ValidateCaptureAsync(ReferralRequest request, string? enrollment,
        CancellationToken cancellationToken)
    {
        if (enrollment is null || !IsArea(request.SupportArea) || !IsReason(request.ReferralReason)
            || request.DetectionSource is not ("Tutor" or "Docente") || request.Observations?.Length > 4000)
            return "Revisa la matrícula, el área, el motivo y las observaciones.";

        var detected = Clean(request.DetectedByTeacherName);
        if (request.DetectionSource == "Docente" && (detected is null || detected.Length > 160))
            return "Ingresa el nombre del docente que detectó el caso.";

        var hasStudents = await tutoring.Students.AsNoTracking().AnyAsync(student => !student.IsDeleted, cancellationToken)
            || await tutoring.GroupStudents.AsNoTracking().AnyAsync(student => !student.IsDeleted, cancellationToken);
        if (!hasStudents)
            return null;

        var exists = await tutoring.Students.AsNoTracking()
                .AnyAsync(student => !student.IsDeleted && student.Matricula == enrollment, cancellationToken)
            || await tutoring.GroupStudents.AsNoTracking()
                .AnyAsync(student => !student.IsDeleted && student.Matricula == enrollment, cancellationToken);

        return exists
            ? null
            : "No se encontró un alumno registrado con esa matrícula en el padrón.";
    }

    private async Task<ReferralResult?> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(Changed);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_referrals_active" or "uq_referrals_request" })
        {
            return Conflict(Duplicate);
        }
    }

    private async Task<ReferralResult> RespondAsync(TutoringReferral item, ReferralOutcome outcome,
        CancellationToken cancellationToken)
    {
        var responses = await ToResponsesAsync([item], cancellationToken);
        return new(outcome, responses[0]);
    }

    private async Task<IReadOnlyList<ReferralResponse>> ToResponsesAsync(IReadOnlyList<TutoringReferral> records,
        CancellationToken cancellationToken)
    {
        if (records.Count == 0)
            return [];

        var enrollments = records.Select(item => item.EnrollmentNumber).Distinct().ToArray();
        var tutors = records.Select(item => item.TutorKey).Distinct().ToArray();
        var students = await directory.FindStudentsByEnrollmentsAsync(enrollments, cancellationToken);
        var teachers = await tutoring.Users.AsNoTracking()
            .Where(item => item.DocenteClave != null && tutors.Contains(item.DocenteClave))
            .Select(item => new { Key = item.DocenteClave!, item.Name })
            .ToDictionaryAsync(item => item.Key, item => item.Name, cancellationToken);

        return records.Select(item =>
        {
            var student = students.GetValueOrDefault(item.EnrollmentNumber);
            return new ReferralResponse(item.Id, item.PeriodId, item.EnrollmentNumber,
                student?.FullName ?? item.EnrollmentNumber, student?.Career ?? "", student?.Semester ?? 0,
                item.TutorKey, teachers.GetValueOrDefault(item.TutorKey), item.DetectionSource,
                item.DetectedByTeacherName, item.SupportArea, item.ReferralReason, item.Observations,
                item.CoordinatorNotes, item.Status, item.IsDeleted, item.CreatedAt, item.UpdatedAt);
        }).ToArray();
    }

    private static void ApplyCapture(TutoringReferral referral, ReferralRequest request, string enrollment)
    {
        referral.EnrollmentNumber = enrollment;
        referral.DetectionSource = request.DetectionSource!;
        referral.DetectedByTeacherName = request.DetectionSource == "Docente" ? Clean(request.DetectedByTeacherName) : null;
        referral.SupportArea = request.SupportArea!;
        referral.ReferralReason = request.ReferralReason!;
        referral.Observations = Clean(request.Observations);
    }

    private static void SetUpdated(TutoringReferral referral, ReferralActor actor)
    {
        referral.UpdatedBy = actor.Email;
        referral.UpdatedIp = actor.Ip;
    }

    private static ReferralResult Invalid(string message) => new(ReferralOutcome.Invalid, Message: message);
    private static ReferralResult Conflict(string message) => new(ReferralOutcome.Conflict, Message: message);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool IsNew(string status) => status is "Sent" or "Unread";
    private static bool IsStatus(string? value) => value is "Sent" or "Received" or "Read" or "Unread" or "Attended" or "Unattended";
    private static bool IsArea(string? value) => value is "Psychology" or "Nursing" or "Performance" or "Tutoring"
        or "SocialWork" or "Academic" or "Sports" or "MaintenanceScholarship" or "TransportScholarship" or "FoodScholarship";
    private static bool IsReason(string? value) => value is "Academic" or "Emotional" or "Personal" or "Discipline" or "Health" or "Socioeconomic";
}
