using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;
using TecNM.Api.Modules.AcademicPeriods;
using TecNM.Api.Modules.Auth;
using TecNM.Api.Modules.Compliance;

namespace TecNM.Api.Modules.TutorRoster;

public sealed class TutorRosterService(
    TecNMDbContext tutoring,
    TimeProvider clock,
    IConfiguration configuration,
    DeliveryScheduleService schedule)
{
    private const int MaxGroupSubjects = 10;
    private static readonly short[] OddSemesters = [1, 3, 5, 7, 9];
    private static readonly short[] EvenSemesters = [2, 4, 6, 8, 10];
    private static readonly StringComparer SpanishNameComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("es-MX"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    public async Task<RosterOperationResult<CoordinatorTutorRosterResponse>> GetCoordinatorRosterAsync(
        int periodId, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        var (parity, allowedSemesters) = ResolveSemesterParity(period.Id, period.Label);

        var assignments = await tutoring.GroupAssignments.AsNoTracking()
            .Where(item => !item.IsDeleted && item.PeriodId == periodId)
            .ToListAsync(cancellationToken);

        var assignmentIds = assignments.Select(a => a.Id).ToArray();
        var studentCounts = assignmentIds.Length == 0
            ? new Dictionary<Guid, int>()
            : await tutoring.GroupStudents.AsNoTracking()
                .Where(s => !s.IsDeleted && assignmentIds.Contains(s.AssignmentId))
                .GroupBy(s => s.AssignmentId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var allActiveUsers = await tutoring.Users.AsNoTracking()
            .Where(u => u.IsActive)
            .ToListAsync(cancellationToken);

        var usersByKey = allActiveUsers
            .Where(u => !string.IsNullOrWhiteSpace(u.DocenteClave))
            .GroupBy(u => u.DocenteClave!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var assignedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<TutorRosterItemResponse>();

        foreach (var a in assignments)
        {
            assignedKeys.Add(a.TeacherKey);
            usersByKey.TryGetValue(a.TeacherKey, out var user);
            items.Add(new TutorRosterItemResponse(
                user?.Id ?? Guid.Empty,
                a.Id,
                a.PeriodId,
                a.TeacherKey,
                user?.Email ?? "",
                user?.Name ?? a.TeacherKey,
                user?.Role ?? "User",
                a.CareerId,
                a.CareerName,
                a.Semester,
                a.Group,
                a.Shift,
                studentCounts.GetValueOrDefault(a.Id),
                HasGroupAssigned: true,
                a.UpdatedAt ?? a.CreatedAt));
        }

        // Incluir tutores autorizados (User) que permanecen sin grupo asignado en este periodo
        foreach (var user in allActiveUsers.Where(u => u.Role == "User"))
        {
            if (!string.IsNullOrWhiteSpace(user.DocenteClave) && assignedKeys.Contains(user.DocenteClave))
                continue;

            items.Add(new TutorRosterItemResponse(
                user.Id,
                null,
                periodId,
                user.DocenteClave ?? "",
                user.Email,
                user.Name,
                user.Role,
                null,
                "",
                null,
                "",
                null,
                0,
                HasGroupAssigned: false,
                user.CreatedAt));
        }

        var orderedTutors = items
            .OrderBy(t => t.FullName, SpanishNameComparer)
            .ThenBy(t => t.Email, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var pendingUsers = allActiveUsers
            .Where(u => u.Role == AuthService.DefaultRole)
            .OrderBy(u => u.Name, SpanishNameComparer)
            .ThenBy(u => u.Email, StringComparer.OrdinalIgnoreCase)
            .Select(u => new PendingUserRosterItemResponse(u.Id, u.Email, u.Name, u.Role, u.CreatedAt))
            .ToArray();

        var reviewers = allActiveUsers
            .Where(u => u.Role == "Reviewer")
            .OrderBy(u => u.Name, SpanishNameComparer)
            .ThenBy(u => u.Email, StringComparer.OrdinalIgnoreCase)
            .Select(u => new PendingUserRosterItemResponse(u.Id, u.Email, u.Name, u.Role, u.CreatedAt))
            .ToArray();

        var rejectionHistory = await tutoring.PendingUserRejections.AsNoTracking()
            .Where(r => !r.IsDeleted)
            .OrderByDescending(r => r.RejectedAt)
            .Take(50)
            .Select(r => new PendingUserRejectionItemResponse(
                r.Id, r.UserId, r.Email, r.FullName, r.Reason, r.RejectedAt, r.RejectedBy))
            .ToArrayAsync(cancellationToken);

        var careers = await LoadCareersAsync(cancellationToken);
        var resetStatus = await EvaluatePeriodResetStatusAsync(period, assignments.Count, cancellationToken);

        return new(RosterOperationStatus.Ok, new CoordinatorTutorRosterResponse(
            period.Id, period.Label, parity, allowedSemesters, window, orderedTutors, reviewers, pendingUsers, rejectionHistory, careers, resetStatus));
    }

    public async Task<RosterOperationResult<RosterImportResponse>> ImportTutorsExcelAsync(
        int periodId, Stream fileStream, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var (rows, parseErrors) = TutorRosterExcelParser.ParseTutors(fileStream);
        var errors = parseErrors.ToList();
        if (rows.Count == 0 && errors.Count == 0)
            return new(RosterOperationStatus.BadRequest, Message: "El archivo Excel no contiene tutores para importar.");

        var created = 0;
        var updated = 0;
        var skipped = errors.Count;
        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var careers = await tutoring.Careers.AsNoTracking().Where(c => !c.IsDeleted).ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            if (!seenEmails.Add(row.Email))
            {
                errors.Add(new(row.RowNumber, $"Correo duplicado en el archivo: {row.Email}."));
                skipped++;
                continue;
            }

            var outcome = await UpsertSingleTutorAsync(
                periodId, null, row.Email, row.FullName, row.CareerName, row.Semester, row.Group, row.Shift,
                careers, actorEmail, actorIp, cancellationToken);

            if (outcome.Error is not null)
            {
                errors.Add(new(row.RowNumber, outcome.Error));
                skipped++;
            }
            else if (outcome.Created)
                created++;
            else
                updated++;
        }

        return new(RosterOperationStatus.Ok, new RosterImportResponse(created, updated, skipped, errors));
    }

    public async Task<RosterOperationResult<TutorRosterItemResponse>> UpsertCoordinatorTutorAsync(
        UpsertCoordinatorTutorRequest request, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(request.PeriodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var email = request.Email.Trim().ToLowerInvariant();
        var fullName = request.FullName.Trim();
        var careerName = request.CareerName.Trim();
        var group = request.Group.Trim().ToUpperInvariant();
        var shift = TutorRosterExcelParser.NormalizeShift(request.Shift);

        if (string.IsNullOrEmpty(email) || !email.Contains('@') || email.Length > 254)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa un correo institucional válido.");
        if (string.IsNullOrEmpty(fullName) || fullName.Length > 160)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa el nombre completo del tutor.");
        if (string.IsNullOrEmpty(careerName) || careerName.Length > 90)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa una carrera válida.");
        var (_, allowedSemesters) = ResolveSemesterParity(period.Id, period.Label);
        if (!allowedSemesters.Contains(request.Semester))
        {
            var parityText = allowedSemesters[0] == 1 ? "impares" : "pares";
            return new(RosterOperationStatus.BadRequest,
                Message: $"El periodo {period.Label} corresponde a semestres {parityText} ({string.Join(", ", allowedSemesters)}).");
        }
        if (string.IsNullOrEmpty(group) || group.Length > 16)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa un grupo válido.");

        var careers = await tutoring.Careers.AsNoTracking().Where(c => !c.IsDeleted).ToListAsync(cancellationToken);
        var outcome = await UpsertSingleTutorAsync(
            request.PeriodId, request.AssignmentId, email, fullName, careerName, request.Semester, group, shift,
            careers, actorEmail, actorIp, cancellationToken);

        if (outcome.Error is not null || outcome.Assignment is null || outcome.User is null)
            return new(outcome.IsConflict ? RosterOperationStatus.Conflict : RosterOperationStatus.BadRequest,
                Message: outcome.Error ?? "No se pudo guardar el tutor.");

        var studentCount = await tutoring.GroupStudents.AsNoTracking()
            .CountAsync(s => !s.IsDeleted && s.AssignmentId == outcome.Assignment.Id, cancellationToken);

        return new(RosterOperationStatus.Ok, new TutorRosterItemResponse(
            outcome.User.Id,
            outcome.Assignment.Id,
            outcome.Assignment.PeriodId,
            outcome.Assignment.TeacherKey,
            outcome.User.Email,
            outcome.User.Name,
            outcome.User.Role,
            outcome.Assignment.CareerId,
            outcome.Assignment.CareerName,
            outcome.Assignment.Semester,
            outcome.Assignment.Group,
            outcome.Assignment.Shift,
            studentCount,
            HasGroupAssigned: true,
            outcome.Assignment.UpdatedAt ?? outcome.Assignment.CreatedAt));
    }

    public async Task<RosterOperationResult<object>> ReleaseCoordinatorTutorGroupAsync(
        Guid assignmentId, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var assignment = await tutoring.GroupAssignments
            .FirstOrDefaultAsync(a => a.Id == assignmentId && !a.IsDeleted, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.NotFound, Message: "La asignación del tutor no existe.");

        var period = await FindPeriodAsync(assignment.PeriodId, cancellationToken);
        if (period is not null)
        {
            var window = EvaluateEditWindow(period.Id, period.Label);
            if (!window.IsEditable)
                return new(RosterOperationStatus.Forbidden, Message: window.Message);
        }

        var now = clock.GetUtcNow();
        assignment.IsDeleted = true;
        assignment.DeletedAt = now;
        assignment.DeletedBy = actorEmail;
        assignment.DeletedIp = actorIp;

        var students = await tutoring.GroupStudents
            .Where(s => s.AssignmentId == assignment.Id && !s.IsDeleted)
            .ToListAsync(cancellationToken);
        foreach (var student in students)
        {
            student.IsDeleted = true;
            student.DeletedAt = now;
            student.DeletedBy = actorEmail;
            student.DeletedIp = actorIp;
        }

        // Conserva intacta la cuenta autorizada del tutor (role = 'User', docente_clave y is_active = true)
        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok);
    }

    public async Task<RosterOperationResult<object>> RemoveCoordinatorTutorAsync(
        Guid assignmentId, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var assignment = await tutoring.GroupAssignments
            .FirstOrDefaultAsync(a => a.Id == assignmentId && !a.IsDeleted, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.NotFound, Message: "La asignación del tutor no existe.");

        var period = await FindPeriodAsync(assignment.PeriodId, cancellationToken);
        if (period is not null)
        {
            var window = EvaluateEditWindow(period.Id, period.Label);
            if (!window.IsEditable)
                return new(RosterOperationStatus.Forbidden, Message: window.Message);
        }

        var now = clock.GetUtcNow();
        assignment.IsDeleted = true;
        assignment.DeletedAt = now;
        assignment.DeletedBy = actorEmail;
        assignment.DeletedIp = actorIp;

        // Soft delete alumnos asociados a esa asignación
        var students = await tutoring.GroupStudents
            .Where(s => s.AssignmentId == assignment.Id && !s.IsDeleted)
            .ToListAsync(cancellationToken);
        foreach (var student in students)
        {
            student.IsDeleted = true;
            student.DeletedAt = now;
            student.DeletedBy = actorEmail;
            student.DeletedIp = actorIp;
        }

        // Si el usuario tiene rol User y ya no tiene otra asignación activa en este periodo, regresar a Pending
        var hasOtherInPeriod = await tutoring.GroupAssignments.AsNoTracking()
            .AnyAsync(a => !a.IsDeleted && a.PeriodId == assignment.PeriodId
                && a.TeacherKey == assignment.TeacherKey && a.Id != assignment.Id, cancellationToken);

        if (!hasOtherInPeriod)
        {
            var user = await tutoring.Users
                .FirstOrDefaultAsync(u => u.DocenteClave == assignment.TeacherKey, cancellationToken);
            if (user is not null && string.Equals(user.Role, "User", StringComparison.Ordinal))
                user.Role = AuthService.DefaultRole; // "Pending"
        }

        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok);
    }

    public async Task<RosterOperationResult<TutorRosterItemResponse>> AuthorizePendingUserAsync(
        Guid userId, int periodId, string? targetRole, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var resolvedRole = string.IsNullOrWhiteSpace(targetRole) ? "User" : targetRole.Trim();
        if (resolvedRole is not ("User" or "Reviewer"))
            return new(RosterOperationStatus.BadRequest, Message: "El rol a asignar debe ser Tutor (User) o Revisor(a) (Reviewer).");

        if (resolvedRole == "User")
        {
            var window = EvaluateEditWindow(period.Id, period.Label);
            if (!window.IsEditable)
                return new(RosterOperationStatus.Forbidden, Message: window.Message);
        }

        var user = await tutoring.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken);
        if (user is null)
            return new(RosterOperationStatus.NotFound, Message: "La cuenta solicitada no existe o está inactiva.");

        var previousRole = user.Role;
        user.Role = resolvedRole;

        if (resolvedRole == "User")
        {
            if (string.IsNullOrWhiteSpace(user.DocenteClave))
                user.DocenteClave = await ResolveOrGenerateTeacherKeyAsync(user.Email, user.Name, cancellationToken);
        }
        else
        {
            user.DocenteClave = null;
        }

        tutoring.AuditLogs.Add(new TutoringAuditLog
        {
            TableName = "users",
            RecordId = user.Id.ToString(),
            Action = "UPDATE",
            Actor = actorEmail,
            ChangedAt = clock.GetUtcNow(),
            OldData = System.Text.Json.JsonSerializer.Serialize(new { role = previousRole }),
            NewData = System.Text.Json.JsonSerializer.Serialize(new { role = resolvedRole, email = user.Email, ip = actorIp }),
            ChangedFields = ["role"]
        });

        await tutoring.SaveChangesAsync(cancellationToken);

        return new(RosterOperationStatus.Ok, new TutorRosterItemResponse(
            user.Id,
            null,
            periodId,
            user.DocenteClave ?? "",
            user.Email,
            user.Name,
            user.Role,
            null,
            "",
            null,
            "",
            null,
            0,
            HasGroupAssigned: false,
            user.CreatedAt));
    }

    public async Task<RosterOperationResult<UserSignatureResponse>> GetUserSignatureAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var user = await tutoring.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new { u.Role, u.SignatureImage, u.SignatureContentType, u.SignatureUpdatedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null)
            return new(RosterOperationStatus.NotFound, Message: "Usuario no encontrado.");
        if (user.Role is not ("Admin" or "User"))
            return new(RosterOperationStatus.Forbidden, Message: "El rol de Revisor(a) no requiere carga de firma digital.");

        var hasSig = user.SignatureImage is { Length: > 0 } && !string.IsNullOrWhiteSpace(user.SignatureContentType);
        var dataUrl = hasSig
            ? $"data:{user.SignatureContentType};base64,{Convert.ToBase64String(user.SignatureImage!)}"
            : null;
        return new(RosterOperationStatus.Ok, new UserSignatureResponse(hasSig, user.SignatureContentType, user.SignatureUpdatedAt, dataUrl));
    }

    public async Task<RosterOperationResult<UserSignatureResponse>> SaveUserSignatureAsync(
        Guid userId, Stream stream, string? declaredContentType, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var user = await tutoring.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken);
        if (user is null)
            return new(RosterOperationStatus.NotFound, Message: "Usuario no encontrado.");
        if (user.Role is not ("Admin" or "User"))
            return new(RosterOperationStatus.Forbidden, Message: "El rol de Revisor(a) no puede registrar firma digital.");

        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, cancellationToken);
        var bytes = ms.ToArray();
        if (bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024)
            return new(RosterOperationStatus.BadRequest, Message: "La imagen de firma debe pesar máximo 2 MB.");

        var detected = DetectSignatureMimeType(bytes);
        if (detected is null)
            return new(RosterOperationStatus.BadRequest, Message: "Formato no compatible. Sube una imagen PNG, JPG o WEBP válida.");

        var now = clock.GetUtcNow();
        user.SignatureImage = bytes;
        user.SignatureContentType = detected;
        user.SignatureUpdatedAt = now;

        tutoring.AuditLogs.Add(new TutoringAuditLog
        {
            TableName = "users",
            RecordId = user.Id.ToString(),
            Action = "UPDATE",
            Actor = actorEmail,
            ChangedAt = now,
            NewData = System.Text.Json.JsonSerializer.Serialize(new { @event = "signature_uploaded", contentType = detected, sizeBytes = bytes.Length, ip = actorIp }),
            ChangedFields = ["signature_image", "signature_content_type", "signature_updated_at"]
        });

        await tutoring.SaveChangesAsync(cancellationToken);

        var dataUrl = $"data:{detected};base64,{Convert.ToBase64String(bytes)}";
        return new(RosterOperationStatus.Ok, new UserSignatureResponse(true, detected, now, dataUrl));
    }

    public async Task<RosterOperationResult<object>> DeleteUserSignatureAsync(
        Guid userId, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var user = await tutoring.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken);
        if (user is null)
            return new(RosterOperationStatus.NotFound, Message: "Usuario no encontrado.");
        if (user.Role is not ("Admin" or "User"))
            return new(RosterOperationStatus.Forbidden, Message: "El rol de Revisor(a) no cuenta con firma digital.");

        user.SignatureImage = null;
        user.SignatureContentType = null;
        user.SignatureUpdatedAt = null;

        tutoring.AuditLogs.Add(new TutoringAuditLog
        {
            TableName = "users",
            RecordId = user.Id.ToString(),
            Action = "UPDATE",
            Actor = actorEmail,
            ChangedAt = clock.GetUtcNow(),
            NewData = System.Text.Json.JsonSerializer.Serialize(new { @event = "signature_deleted", ip = actorIp }),
            ChangedFields = ["signature_image", "signature_content_type", "signature_updated_at"]
        });

        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok);
    }

    private static string? DetectSignatureMimeType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 && bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return "image/png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "image/jpeg";
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8))
            return "image/webp";
        return null;
    }

    public async Task<RosterOperationResult<PendingUserRejectionItemResponse>> RejectPendingUserAsync(
        Guid userId, string? reason, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var user = await tutoring.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken);
        if (user is null)
            return new(RosterOperationStatus.NotFound, Message: "La solicitud pendiente no existe.");
        if (!string.Equals(user.Role, AuthService.DefaultRole, StringComparison.Ordinal))
            return new(RosterOperationStatus.BadRequest, Message: "Solo se pueden rechazar cuentas con rol pendiente.");

        var cleanReason = string.IsNullOrWhiteSpace(reason)
            ? "Sin motivo especificado"
            : Truncate(reason.Trim(), 300);
        var now = clock.GetUtcNow();

        user.IsActive = false;

        var record = new TutoringPendingUserRejection
        {
            UserId = user.Id,
            Email = user.Email,
            FullName = user.Name,
            Reason = cleanReason,
            RejectedAt = now,
            RejectedBy = actorEmail,
            CreatedBy = actorEmail,
            CreatedIp = actorIp
        };
        tutoring.PendingUserRejections.Add(record);

        await tutoring.SaveChangesAsync(cancellationToken);

        return new(RosterOperationStatus.Ok, new PendingUserRejectionItemResponse(
            record.Id, record.UserId, record.Email, record.FullName, record.Reason, record.RejectedAt, record.RejectedBy));
    }

    public async Task<RosterOperationResult<PeriodResetResultResponse>> ResetPeriodAssignmentsAsync(
        int periodId, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var assignments = await tutoring.GroupAssignments
            .Where(a => !a.IsDeleted && a.PeriodId == periodId)
            .ToListAsync(cancellationToken);

        var status = await EvaluatePeriodResetStatusAsync(period, assignments.Count, cancellationToken);
        if (!status.CanReset)
            return new(RosterOperationStatus.BadRequest, Message: status.Message);

        var now = clock.GetUtcNow();
        var assignmentIds = assignments.Select(a => a.Id).ToArray();
        foreach (var assignment in assignments)
        {
            assignment.IsDeleted = true;
            assignment.DeletedAt = now;
            assignment.DeletedBy = actorEmail;
            assignment.DeletedIp = actorIp;
        }

        if (assignmentIds.Length > 0)
        {
            var students = await tutoring.GroupStudents
                .Where(s => !s.IsDeleted && assignmentIds.Contains(s.AssignmentId))
                .ToListAsync(cancellationToken);
            foreach (var student in students)
            {
                student.IsDeleted = true;
                student.DeletedAt = now;
                student.DeletedBy = actorEmail;
                student.DeletedIp = actorIp;
            }
        }

        await tutoring.SaveChangesAsync(cancellationToken);

        var authorizedCount = await tutoring.Users.AsNoTracking()
            .CountAsync(u => u.IsActive && u.Role == "User", cancellationToken);

        return new(RosterOperationStatus.Ok, new PeriodResetResultResponse(
            periodId,
            assignments.Count,
            authorizedCount,
            $"Reinicio aplicado en {period.Label}: {assignments.Count} asignación(es) de grupo desvinculadas. Los {authorizedCount} tutores autorizados permanecen activos sin grupo asignado."));
    }

    public async Task<RosterOperationResult<TutorOwnRosterResponse>> GetTutorOwnRosterAsync(
        int periodId, string teacherKey, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        var (parity, allowedSemesters) = ResolveSemesterParity(period.Id, period.Label);
        var careers = await LoadCareersAsync(cancellationToken);

        var assignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == periodId && a.TeacherKey == teacherKey, cancellationToken);

        if (assignment is null)
        {
            return new(RosterOperationStatus.Ok, new TutorOwnRosterResponse(
                period.Id, period.Label, parity, allowedSemesters, window, null, [], [], MaxGroupSubjects, [], careers));
        }

        var rawStudents = await tutoring.GroupStudents.AsNoTracking()
            .Where(s => !s.IsDeleted && s.AssignmentId == assignment.Id)
            .ToListAsync(cancellationToken);

        var students = rawStudents
            .Select(s =>
            {
                var canonical = TutorRosterExcelParser.FormatCanonicalName(s.PaternalLastName, s.MaternalLastName, s.FirstNames);
                var display = string.IsNullOrWhiteSpace(canonical) ? s.FullName : canonical;
                return (Entity: s, Display: display);
            })
            .OrderBy(x => x.Display, SpanishNameComparer)
            .ThenBy(x => x.Entity.Matricula, StringComparer.OrdinalIgnoreCase)
            .Select((x, idx) => new GroupStudentRowResponse(
                x.Entity.Id,
                idx + 1,
                x.Entity.Matricula,
                x.Entity.FirstNames,
                x.Entity.PaternalLastName,
                x.Entity.MaternalLastName,
                x.Display,
                x.Entity.Sex,
                x.Entity.IsRepeatingSemester))
            .ToArray();

        var user = await tutoring.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.DocenteClave == teacherKey, cancellationToken);

        var assignmentDto = new TutorRosterItemResponse(
            user?.Id ?? Guid.Empty,
            assignment.Id,
            assignment.PeriodId,
            assignment.TeacherKey,
            user?.Email ?? "",
            user?.Name ?? teacherKey,
            user?.Role ?? "User",
            assignment.CareerId,
            assignment.CareerName,
            assignment.Semester,
            assignment.Group,
            assignment.Shift,
            students.Length,
            HasGroupAssigned: true,
            assignment.UpdatedAt ?? assignment.CreatedAt);

        var subjects = await tutoring.GroupSubjects.AsNoTracking()
            .Where(s => !s.IsDeleted && s.AssignmentId == assignment.Id)
            .OrderBy(s => s.SubjectOrder)
            .ThenBy(s => s.SubjectName)
            .Select(s => new GroupSubjectRowResponse(s.Id, s.SubjectOrder, s.SubjectCode, s.SubjectName, s.TeacherName))
            .ToArrayAsync(cancellationToken);

        var copySources = await LoadSubjectCopySourcesAsync(teacherKey, assignment.Id, cancellationToken);

        return new(RosterOperationStatus.Ok, new TutorOwnRosterResponse(
            period.Id, period.Label, parity, allowedSemesters, window, assignmentDto, students, subjects, MaxGroupSubjects, copySources, careers));
    }

    public Task<RosterOperationResult<TutorRosterItemResponse>> UpdateTutorOwnGroupAsync(
        UpdateTutorGroupRequest request, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        return Task.FromResult(new RosterOperationResult<TutorRosterItemResponse>(
            RosterOperationStatus.Forbidden,
            Message: "Los datos de tu grupo son administrados exclusivamente por Coordinación y están en modo solo lectura."));
    }

    public async Task<RosterOperationResult<RosterImportResponse>> ImportStudentsExcelAsync(
        int periodId, Stream fileStream, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var (rows, parseErrors) = TutorRosterExcelParser.ParseStudents(fileStream);
        var errors = parseErrors.ToList();
        if (rows.Count == 0 && errors.Count == 0)
            return new(RosterOperationStatus.BadRequest, Message: "El archivo Excel no contiene alumnos para importar.");

        var assignment = await tutoring.GroupAssignments
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == periodId && a.TeacherKey == teacherKey, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.BadRequest, Message: "Aún no cuentas con un grupo asignado en este periodo. Consulta con Coordinación antes de cargar tu lista de alumnos.");

        // Reemplazo limpio (soft delete de lista previa)
        var now = clock.GetUtcNow();
        var existing = await tutoring.GroupStudents
            .Where(s => s.AssignmentId == assignment.Id && !s.IsDeleted)
            .ToListAsync(cancellationToken);
        foreach (var prev in existing)
        {
            prev.IsDeleted = true;
            prev.DeletedAt = now;
            prev.DeletedBy = actorEmail;
            prev.DeletedIp = actorIp;
        }
        await tutoring.SaveChangesAsync(cancellationToken);

        var created = 0;
        var skipped = errors.Count;
        var seenMatriculas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var orderedRows = rows
            .OrderBy(r => r.FullName, SpanishNameComparer)
            .ThenBy(r => r.Matricula, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var masterBatch = new List<(string Matricula, string FullName, string? Sex)>();

        foreach (var row in orderedRows)
        {
            if (!seenMatriculas.Add(row.Matricula))
            {
                errors.Add(new(row.RowNumber, $"Matrícula duplicada en el archivo: {row.Matricula}."));
                skipped++;
                continue;
            }

            created++;
            tutoring.GroupStudents.Add(new TutoringGroupStudent
            {
                AssignmentId = assignment.Id,
                ListNumber = created,
                Matricula = row.Matricula,
                FirstNames = row.FirstNames,
                PaternalLastName = row.PaternalLastName,
                MaternalLastName = row.MaternalLastName,
                FullName = row.FullName,
                IsRepeatingSemester = row.IsRepeatingSemester,
                Sex = row.Sex,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            });
            masterBatch.Add((row.Matricula, row.FullName, row.Sex));
        }

        await UpsertMasterStudentsAsync(assignment, masterBatch, actorEmail, actorIp, cancellationToken);
        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok, new RosterImportResponse(created, 0, skipped, errors));
    }

    public async Task<RosterOperationResult<GroupStudentRowResponse>> UpsertGroupStudentAsync(
        UpsertGroupStudentRequest request, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(request.PeriodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var assignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == request.PeriodId && a.TeacherKey == teacherKey, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.BadRequest, Message: "Aún no cuentas con un grupo asignado en este periodo. Consulta con Coordinación.");

        var matricula = string.Concat(request.Matricula.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        var firstNames = string.Join(' ', request.FirstNames.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var paternal = string.Join(' ', request.PaternalLastName.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var maternal = string.Join(' ', (request.MaternalLastName ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var sex = TutorRosterExcelParser.NormalizeSex(request.Sex);

        if (string.IsNullOrEmpty(matricula) || matricula.Length > 32)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa una matrícula válida.");
        if (string.IsNullOrEmpty(firstNames) || firstNames.Length > 120)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa el o los nombres del alumno.");
        if (string.IsNullOrEmpty(paternal) || paternal.Length > 80)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa el apellido paterno del alumno.");
        if (maternal.Length > 80)
            return new(RosterOperationStatus.BadRequest, Message: "El apellido materno excede 80 caracteres.");
        if (!string.IsNullOrWhiteSpace(request.Sex) && sex is null)
            return new(RosterOperationStatus.BadRequest, Message: "El sexo debe ser H o M.");

        var fullName = Truncate(TutorRosterExcelParser.FormatCanonicalName(paternal, maternal, firstNames), 160);

        TutoringGroupStudent? entity = null;
        if (request.Id.HasValue)
        {
            entity = await tutoring.GroupStudents
                .FirstOrDefaultAsync(s => s.Id == request.Id.Value && s.AssignmentId == assignment.Id && !s.IsDeleted, cancellationToken);
            if (entity is null)
                return new(RosterOperationStatus.NotFound, Message: "El alumno seleccionado no pertenece a tu grupo.");
        }

        var duplicate = await tutoring.GroupStudents.AsNoTracking()
            .AnyAsync(s => !s.IsDeleted && s.AssignmentId == assignment.Id && s.Matricula == matricula
                && (entity == null || s.Id != entity.Id), cancellationToken);
        if (duplicate)
            return new(RosterOperationStatus.Conflict, Message: $"La matrícula {matricula} ya está registrada en tu grupo.");

        if (entity is null)
        {
            entity = new TutoringGroupStudent
            {
                AssignmentId = assignment.Id,
                ListNumber = 1,
                Matricula = matricula,
                FirstNames = firstNames,
                PaternalLastName = paternal,
                MaternalLastName = maternal,
                FullName = fullName,
                IsRepeatingSemester = request.IsRepeatingSemester,
                Sex = sex,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            };
            tutoring.GroupStudents.Add(entity);
        }
        else
        {
            entity.Matricula = matricula;
            entity.FirstNames = firstNames;
            entity.PaternalLastName = paternal;
            entity.MaternalLastName = maternal;
            entity.FullName = fullName;
            entity.IsRepeatingSemester = request.IsRepeatingSemester;
            entity.Sex = sex;
            entity.UpdatedBy = actorEmail;
            entity.UpdatedIp = actorIp;
        }

        await UpsertMasterStudentsAsync(assignment, [(matricula, fullName, sex)], actorEmail, actorIp, cancellationToken);
        await tutoring.SaveChangesAsync(cancellationToken);
        await ResequenceGroupStudentsAlphabeticallyAsync(assignment.Id, cancellationToken);

        return new(RosterOperationStatus.Ok, new GroupStudentRowResponse(
            entity.Id, entity.ListNumber, entity.Matricula, entity.FirstNames,
            entity.PaternalLastName, entity.MaternalLastName, entity.FullName, entity.Sex, entity.IsRepeatingSemester));
    }

    public async Task<RosterOperationResult<object>> RemoveGroupStudentAsync(
        Guid studentId, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var student = await tutoring.GroupStudents
            .FirstOrDefaultAsync(s => s.Id == studentId && !s.IsDeleted, cancellationToken);
        if (student is null)
            return new(RosterOperationStatus.NotFound, Message: "El alumno no existe en la lista.");

        var assignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == student.AssignmentId && !a.IsDeleted && a.TeacherKey == teacherKey, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.Forbidden, Message: "No tienes permiso para modificar alumnos de otro grupo.");

        var period = await FindPeriodAsync(assignment.PeriodId, cancellationToken);
        if (period is not null)
        {
            var window = EvaluateEditWindow(period.Id, period.Label);
            if (!window.IsEditable)
                return new(RosterOperationStatus.Forbidden, Message: window.Message);
        }

        student.IsDeleted = true;
        student.DeletedAt = clock.GetUtcNow();
        student.DeletedBy = actorEmail;
        student.DeletedIp = actorIp;
        await tutoring.SaveChangesAsync(cancellationToken);
        await ResequenceGroupStudentsAlphabeticallyAsync(student.AssignmentId, cancellationToken);
        return new(RosterOperationStatus.Ok);
    }

    private async Task ResequenceGroupStudentsAlphabeticallyAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var active = await tutoring.GroupStudents
            .Where(s => !s.IsDeleted && s.AssignmentId == assignmentId)
            .ToListAsync(cancellationToken);
        if (active.Count == 0) return;

        var ordered = active
            .OrderBy(s => s.FullName, SpanishNameComparer)
            .ThenBy(s => s.Matricula, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var changed = false;
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].ListNumber != i + 1)
            {
                ordered[i].ListNumber = i + 1;
                changed = true;
            }
        }
        if (changed)
            await tutoring.SaveChangesAsync(cancellationToken);
    }

    public async Task<RosterOperationResult<GroupSubjectRowResponse>> UpsertGroupSubjectAsync(
        UpsertGroupSubjectRequest request, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(request.PeriodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var assignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == request.PeriodId && a.TeacherKey == teacherKey, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.BadRequest, Message: "Aún no cuentas con un grupo asignado en este periodo. Consulta con Coordinación.");

        var subjectCode = string.Join(' ', request.SubjectCode.Trim().ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var subjectName = string.Join(' ', request.SubjectName.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var teacherName = string.Join(' ', request.TeacherName.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (string.IsNullOrEmpty(subjectCode) || subjectCode.Length > 32)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa una clave de asignatura válida (máx. 32 caracteres).");
        if (string.IsNullOrEmpty(subjectName) || subjectName.Length > 160)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa el nombre de la asignatura (máx. 160 caracteres).");
        if (string.IsNullOrEmpty(teacherName) || teacherName.Length > 160)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa el nombre del docente que imparte la asignatura.");

        var activeSubjects = await tutoring.GroupSubjects
            .Where(s => !s.IsDeleted && s.AssignmentId == assignment.Id)
            .OrderBy(s => s.SubjectOrder)
            .ThenBy(s => s.CreatedAt)
            .ToListAsync(cancellationToken);

        TutoringGroupSubject? entity = null;
        if (request.Id.HasValue)
        {
            entity = activeSubjects.FirstOrDefault(s => s.Id == request.Id.Value);
            if (entity is null)
                return new(RosterOperationStatus.NotFound, Message: "La asignatura seleccionada no pertenece a tu grupo.");
        }
        else if (activeSubjects.Count >= MaxGroupSubjects)
        {
            return new(RosterOperationStatus.BadRequest,
                Message: $"Has alcanzado el límite máximo de {MaxGroupSubjects} asignaturas para este grupo/periodo.");
        }

        var duplicateCode = activeSubjects.Any(s =>
            string.Equals(s.SubjectCode, subjectCode, StringComparison.OrdinalIgnoreCase)
            && (entity is null || s.Id != entity.Id));
        if (duplicateCode)
            return new(RosterOperationStatus.Conflict,
                Message: $"La clave de asignatura '{subjectCode}' ya está registrada en este grupo.");

        if (entity is null)
        {
            entity = new TutoringGroupSubject
            {
                AssignmentId = assignment.Id,
                SubjectOrder = (short)(activeSubjects.Count + 1),
                SubjectCode = subjectCode,
                SubjectName = subjectName,
                TeacherName = teacherName,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            };
            tutoring.GroupSubjects.Add(entity);
        }
        else
        {
            entity.SubjectCode = subjectCode;
            entity.SubjectName = subjectName;
            entity.TeacherName = teacherName;
            entity.UpdatedBy = actorEmail;
            entity.UpdatedIp = actorIp;
        }

        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok, new GroupSubjectRowResponse(
            entity.Id, entity.SubjectOrder, entity.SubjectCode, entity.SubjectName, entity.TeacherName));
    }

    public async Task<RosterOperationResult<object>> RemoveGroupSubjectAsync(
        Guid subjectId, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var subject = await tutoring.GroupSubjects
            .FirstOrDefaultAsync(s => s.Id == subjectId && !s.IsDeleted, cancellationToken);
        if (subject is null)
            return new(RosterOperationStatus.NotFound, Message: "La asignatura no existe en tu lista.");

        var assignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == subject.AssignmentId && !a.IsDeleted && a.TeacherKey == teacherKey, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.Forbidden, Message: "No tienes permiso para modificar asignaturas de otro grupo.");

        var period = await FindPeriodAsync(assignment.PeriodId, cancellationToken);
        if (period is not null)
        {
            var window = EvaluateEditWindow(period.Id, period.Label);
            if (!window.IsEditable)
                return new(RosterOperationStatus.Forbidden, Message: window.Message);
        }

        subject.IsDeleted = true;
        subject.DeletedAt = clock.GetUtcNow();
        subject.DeletedBy = actorEmail;
        subject.DeletedIp = actorIp;
        await tutoring.SaveChangesAsync(cancellationToken);

        var remaining = await tutoring.GroupSubjects
            .Where(s => !s.IsDeleted && s.AssignmentId == subject.AssignmentId)
            .OrderBy(s => s.SubjectOrder)
            .ThenBy(s => s.CreatedAt)
            .ToListAsync(cancellationToken);
        for (var i = 0; i < remaining.Count; i++)
            remaining[i].SubjectOrder = (short)(i + 1);
        if (remaining.Count > 0)
            await tutoring.SaveChangesAsync(cancellationToken);

        return new(RosterOperationStatus.Ok);
    }

    public async Task<RosterOperationResult<CopyGroupSubjectsResponse>> CopyGroupSubjectsAsync(
        CopyGroupSubjectsRequest request, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(request.TargetPeriodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var targetAssignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == request.TargetPeriodId && a.TeacherKey == teacherKey, cancellationToken);
        if (targetAssignment is null)
            return new(RosterOperationStatus.BadRequest, Message: "Aún no cuentas con un grupo asignado en este periodo. Consulta con Coordinación.");

        var sourceAssignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.SourceAssignmentId && a.TeacherKey == teacherKey, cancellationToken);
        if (sourceAssignment is null || sourceAssignment.Id == targetAssignment.Id)
            return new(RosterOperationStatus.NotFound, Message: "El periodo o grupo origen seleccionado no está disponible para copiar asignaturas.");

        var sourceSubjects = await tutoring.GroupSubjects.AsNoTracking()
            .Where(s => !s.IsDeleted && s.AssignmentId == sourceAssignment.Id)
            .OrderBy(s => s.SubjectOrder)
            .ThenBy(s => s.CreatedAt)
            .ToListAsync(cancellationToken);
        if (sourceSubjects.Count == 0)
            return new(RosterOperationStatus.BadRequest, Message: "El grupo origen no tiene asignaturas registradas para copiar.");

        var targetSubjects = await tutoring.GroupSubjects
            .Where(s => !s.IsDeleted && s.AssignmentId == targetAssignment.Id)
            .OrderBy(s => s.SubjectOrder)
            .ThenBy(s => s.CreatedAt)
            .ToListAsync(cancellationToken);

        var existingCodes = new HashSet<string>(
            targetSubjects.Select(s => NormalizeSubjectCode(s.SubjectCode)),
            StringComparer.OrdinalIgnoreCase);

        var copiedCount = 0;
        var skippedDuplicates = 0;
        var skippedByLimit = 0;

        foreach (var src in sourceSubjects)
        {
            var code = NormalizeSubjectCode(src.SubjectCode);
            if (existingCodes.Contains(code))
            {
                skippedDuplicates++;
                continue;
            }
            if (targetSubjects.Count >= MaxGroupSubjects)
            {
                skippedByLimit++;
                continue;
            }

            var entity = new TutoringGroupSubject
            {
                AssignmentId = targetAssignment.Id,
                SubjectOrder = (short)(targetSubjects.Count + 1),
                SubjectCode = code,
                SubjectName = src.SubjectName.Trim(),
                TeacherName = src.TeacherName.Trim(),
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            };
            tutoring.GroupSubjects.Add(entity);
            targetSubjects.Add(entity);
            existingCodes.Add(code);
            copiedCount++;
        }

        if (copiedCount > 0)
            await tutoring.SaveChangesAsync(cancellationToken);

        var ordered = targetSubjects
            .OrderBy(s => s.SubjectOrder)
            .ThenBy(s => s.SubjectName)
            .Select(s => new GroupSubjectRowResponse(s.Id, s.SubjectOrder, s.SubjectCode, s.SubjectName, s.TeacherName))
            .ToArray();

        var summary = copiedCount > 0
            ? $"Se copiaron {copiedCount} asignatura(s)."
            : "No se agregaron nuevas asignaturas.";
        if (skippedDuplicates > 0)
            summary += $" {skippedDuplicates} omitida(s) por clave duplicada.";
        if (skippedByLimit > 0)
            summary += $" {skippedByLimit} omitida(s) por alcanzar el límite de {MaxGroupSubjects}.";

        return new(RosterOperationStatus.Ok, new CopyGroupSubjectsResponse(
            copiedCount, skippedDuplicates, skippedByLimit, ordered.Length, summary, ordered));
    }

    private async Task<SubjectCopySourceResponse[]> LoadSubjectCopySourcesAsync(
        string teacherKey, Guid currentAssignmentId, CancellationToken cancellationToken)
    {
        var previousAssignments = await tutoring.GroupAssignments.AsNoTracking()
            .Where(a => a.TeacherKey == teacherKey && a.Id != currentAssignmentId)
            .OrderByDescending(a => a.PeriodId)
            .ThenByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);

        if (previousAssignments.Count == 0)
            return [];

        var assignmentIds = previousAssignments.Select(a => a.Id).ToArray();
        var counts = await tutoring.GroupSubjects.AsNoTracking()
            .Where(s => !s.IsDeleted && assignmentIds.Contains(s.AssignmentId))
            .GroupBy(s => s.AssignmentId)
            .Select(g => new { AssignmentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.AssignmentId, x => x.Count, cancellationToken);

        if (counts.Count == 0)
            return [];

        var periodIds = previousAssignments.Select(a => a.PeriodId).Distinct().ToArray();
        var periodLabels = await tutoring.AcademicPeriods.AsNoTracking()
            .Where(p => periodIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Label, cancellationToken);

        return previousAssignments
            .Where(a => counts.ContainsKey(a.Id))
            .Select(a => new SubjectCopySourceResponse(
                a.Id,
                a.PeriodId,
                periodLabels.TryGetValue(a.PeriodId, out var label) ? label : $"Periodo {a.PeriodId}",
                a.CareerName,
                a.Semester,
                a.Group,
                counts[a.Id]))
            .ToArray();
    }

    private static string NormalizeSubjectCode(string value) =>
        string.Join(' ', value.Trim().ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public (byte[] Content, string FileName)? ReadTemplateFile(bool forTutors)
    {
        var templatesDir = configuration["Compliance:TemplatesPath"]?.Trim();
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(templatesDir))
            candidates.Add(templatesDir);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "templates"));
        candidates.Add(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "docs", "formats", "templates")));
        candidates.Add(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "docs", "formats", "templates")));

        var fileName = forTutors ? "Asigancion de tutores.xlsx" : "Lista de alumnos del tutor.xlsx";
        var downloadName = forTutors ? "Asignacion_de_tutores.xlsx" : "Lista_de_alumnos_del_tutor.xlsx";

        foreach (var dir in candidates)
        {
            var full = Path.Combine(dir, fileName);
            if (File.Exists(full))
                return (File.ReadAllBytes(full), downloadName);
        }
        return null;
    }

    public RosterEditWindowResponse EvaluateEditWindow(int periodId, string periodLabel)
    {
        var months = AcademicPeriodService.GetReportMonths(periodId, periodLabel);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

        if (months.Length == 0)
            return new(true, today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                today.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "Ventana de edición abierta.");

        var start = months[0];
        var end = start.AddMonths(1).AddDays(-1);
        var isEditable = today <= end;
        var message = isEditable
            ? $"Edición habilitada durante el primer mes del periodo (hasta el {end:dd/MM/yyyy})."
            : $"La ventana de edición del primer mes cerró el {end:dd/MM/yyyy}. Las listas están en modo solo lectura.";

        return new(isEditable, start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), message);
    }

    private async Task<(bool Created, TutoringGroupAssignment? Assignment, User? User, string? Error, bool IsConflict)> UpsertSingleTutorAsync(
        int periodId,
        Guid? assignmentId,
        string email,
        string fullName,
        string careerName,
        short semester,
        string group,
        string? shift,
        List<AcademicCareer> careers,
        string actorEmail,
        string actorIp,
        CancellationToken cancellationToken)
    {
        var user = await tutoring.Users
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email || u.Username.ToLower() == email, cancellationToken);

        var teacherKey = user?.DocenteClave;
        if (string.IsNullOrWhiteSpace(teacherKey))
            teacherKey = await ResolveOrGenerateTeacherKeyAsync(email, fullName, cancellationToken);

        var matchedCareer = MatchCareer(careers, careerName);
        var resolvedCareerName = matchedCareer?.Name ?? (careerName.Length > 90 ? careerName[..90] : careerName);
        var normalizedGroup = NormalizeGroupCode(group);
        var resolvedGroup = normalizedGroup.Length > 16 ? normalizedGroup[..16] : normalizedGroup;

        TutoringGroupAssignment? assignment = null;
        if (assignmentId.HasValue)
        {
            assignment = await tutoring.GroupAssignments
                .FirstOrDefaultAsync(a => a.Id == assignmentId.Value && !a.IsDeleted, cancellationToken);
        }
        assignment ??= await tutoring.GroupAssignments
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == periodId && a.TeacherKey == teacherKey, cancellationToken);

        var duplicate = await FindDuplicateGroupAssignmentAsync(
            periodId, resolvedCareerName, matchedCareer?.Id, semester, resolvedGroup,
            assignment?.Id, teacherKey, cancellationToken);
        if (duplicate is not null)
        {
            return (false, null, null,
                BuildDuplicateGroupMessage(duplicate.TeacherKey, resolvedCareerName, semester, resolvedGroup),
                true);
        }

        if (user is null)
        {
            user = new User
            {
                Username = email,
                Email = email,
                Password = null,
                Name = fullName.Length > 160 ? fullName[..160] : fullName,
                Role = "User",
                DocenteClave = teacherKey,
                IsActive = true,
                CreatedAt = clock.GetUtcNow()
            };
            tutoring.Users.Add(user);
        }
        else
        {
            if (string.Equals(user.Role, AuthService.DefaultRole, StringComparison.Ordinal))
                user.Role = "User"; // Promueve Pending -> User; conserva Admin si ya lo era
            if (string.IsNullOrWhiteSpace(user.DocenteClave))
                user.DocenteClave = teacherKey;
            if (!string.IsNullOrWhiteSpace(fullName))
                user.Name = fullName.Length > 160 ? fullName[..160] : fullName;
            user.IsActive = true;
        }

        var created = assignment is null;
        if (assignment is null)
        {
            assignment = new TutoringGroupAssignment
            {
                PeriodId = periodId,
                TeacherKey = teacherKey,
                CareerId = matchedCareer?.Id,
                CareerName = resolvedCareerName,
                Semester = semester,
                Group = resolvedGroup,
                Shift = shift,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            };
            tutoring.GroupAssignments.Add(assignment);
        }
        else
        {
            assignment.CareerId = matchedCareer?.Id;
            assignment.CareerName = resolvedCareerName;
            assignment.Semester = semester;
            assignment.Group = resolvedGroup;
            assignment.Shift = shift;
            assignment.UpdatedBy = actorEmail;
            assignment.UpdatedIp = actorIp;
        }

        await tutoring.SaveChangesAsync(cancellationToken);
        return (created, assignment, user, null, false);
    }

    private async Task<TutoringGroupAssignment?> FindDuplicateGroupAssignmentAsync(
        int periodId,
        string resolvedCareerName,
        int? careerId,
        short semester,
        string normalizedGroup,
        Guid? excludeAssignmentId,
        string excludeTeacherKey,
        CancellationToken cancellationToken)
    {
        var candidates = await tutoring.GroupAssignments.AsNoTracking()
            .Where(a => !a.IsDeleted && a.PeriodId == periodId && a.Semester == semester)
            .ToListAsync(cancellationToken);

        var targetCareerNorm = NormalizeForMatch(resolvedCareerName);
        var isSingleTarget = IsSingleGroupCode(normalizedGroup);
        return candidates.FirstOrDefault(a =>
            a.Id != excludeAssignmentId
            && !string.Equals(a.TeacherKey, excludeTeacherKey, StringComparison.OrdinalIgnoreCase)
            && ((careerId.HasValue && a.CareerId == careerId.Value)
                || NormalizeForMatch(a.CareerName) == targetCareerNorm)
            && (isSingleTarget
                ? IsSingleGroupCode(a.Group)
                : !IsSingleGroupCode(a.Group) && NormalizeGroupCode(a.Group) == normalizedGroup));
    }

    private static bool IsSingleGroupCode(string? raw)
    {
        var norm = NormalizeForMatch(raw ?? "");
        return norm is "" or "unico" or "grupo unico";
    }

    private static string BuildDuplicateGroupMessage(
        string conflictingTeacherKey, string careerName, short semester, string groupCode) =>
        IsSingleGroupCode(groupCode)
            ? $"Ya existe un tutor ({conflictingTeacherKey}) con grupo único en {careerName}, {semester}° semestre para este periodo. Activa el switch de varios grupos y asigna un grupo específico (ej. 1, 2, A, B) o cambia de carrera/semestre."
            : $"Ya existe otro tutor ({conflictingTeacherKey}) asignado a {careerName}, {semester}° semestre, grupo {groupCode} en este periodo. Puedes asignar un grupo distinto (ej. A, B, 1, 2).";

    private static string NormalizeGroupCode(string raw)
    {
        var collapsed = string.Join(' ', raw.Trim().ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return IsSingleGroupCode(collapsed) ? "ÚNICO" : collapsed;
    }

    private async Task<string> ResolveOrGenerateTeacherKeyAsync(string email, string fullName, CancellationToken cancellationToken)
    {
        var usedKeys = (await tutoring.Users.AsNoTracking()
            .Where(u => u.DocenteClave != null)
            .Select(u => u.DocenteClave!)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Generar clave única interna T0001..T9999 (<= 5 chars)
        for (var i = 1; i <= 9999; i++)
        {
            var candidate = $"T{i:0000}";
            if (!usedKeys.Contains(candidate))
                return candidate;
        }

        throw new InvalidOperationException("No hay claves de docente disponibles.");
    }

    private async Task UpsertMasterStudentsAsync(
        TutoringGroupAssignment assignment,
        IReadOnlyList<(string Matricula, string FullName, string? Sex)> students,
        string actorEmail,
        string actorIp,
        CancellationToken cancellationToken)
    {
        if (students.Count == 0)
            return;

        var normalized = students
            .Select(s => (Matricula: s.Matricula.Trim().ToUpperInvariant(), FullName: s.FullName.Trim(), s.Sex))
            .Where(s => s.Matricula.Length > 0 && s.Matricula.Length <= 32)
            .GroupBy(s => s.Matricula, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .ToArray();
        if (normalized.Length == 0)
            return;

        var keys = normalized.Select(s => s.Matricula).ToArray();
        var existing = await tutoring.Students
            .Where(s => keys.Contains(s.Matricula))
            .ToDictionaryAsync(s => s.Matricula, StringComparer.OrdinalIgnoreCase, cancellationToken);

        int? validCareerId = null;
        if (assignment.CareerId is > 0
            && await tutoring.Careers.AsNoTracking().AnyAsync(c => !c.IsDeleted && c.Id == assignment.CareerId.Value, cancellationToken))
        {
            validCareerId = assignment.CareerId.Value;
        }

        foreach (var entry in normalized)
        {
            var (firstName, lastNames) = SplitFullName(entry.FullName);
            if (existing.TryGetValue(entry.Matricula, out var master))
            {
                var changed = false;
                if (!string.IsNullOrWhiteSpace(firstName) && (master.FirstName != firstName || master.LastNames != lastNames))
                {
                    master.FirstName = firstName;
                    master.LastNames = lastNames;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(entry.Sex) && master.Sex != entry.Sex)
                {
                    master.Sex = entry.Sex;
                    changed = true;
                }
                if (validCareerId.HasValue && master.CareerId != validCareerId)
                {
                    master.CareerId = validCareerId;
                    changed = true;
                }
                if (assignment.Semester > 0 && master.Semester != assignment.Semester)
                {
                    master.Semester = assignment.Semester;
                    changed = true;
                }
                if (master.IsDeleted)
                {
                    master.IsDeleted = false;
                    master.DeletedAt = null;
                    master.DeletedBy = null;
                    master.DeletedIp = null;
                    master.Status = "Activo";
                    changed = true;
                }
                if (changed)
                {
                    master.UpdatedBy = actorEmail;
                    master.UpdatedIp = actorIp;
                }
            }
            else
            {
                tutoring.Students.Add(new TutoringStudent
                {
                    Matricula = entry.Matricula,
                    FirstName = firstName.Length > 0 ? firstName : entry.Matricula,
                    LastNames = lastNames,
                    Sex = entry.Sex,
                    CareerId = validCareerId,
                    Semester = assignment.Semester > 0 ? assignment.Semester : null,
                    Status = "Activo",
                    CreatedBy = actorEmail,
                    CreatedIp = actorIp
                });
            }
        }
    }

    private static (string FirstName, string LastNames) SplitFullName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return ("", "");
        if (parts.Length == 1)
            return (Truncate(parts[0], 120), "");
        if (parts.Length == 2)
            return (Truncate(parts[0], 120), Truncate(parts[1], 120));

        var firstName = string.Join(' ', parts[..^2]);
        var lastNames = string.Join(' ', parts[^2..]);
        return (Truncate(firstName, 120), Truncate(lastNames, 120));
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    public static (string Parity, short[] AllowedSemesters) ResolveSemesterParity(int periodId, string periodLabel)
    {
        var months = AcademicPeriodService.GetReportMonths(periodId, periodLabel);
        var isOdd = months.Length > 0
            ? months[0].Month == 9
            : periodLabel.TrimStart().StartsWith("ago", StringComparison.OrdinalIgnoreCase)
              || periodLabel.TrimStart().StartsWith("jul", StringComparison.OrdinalIgnoreCase)
              || periodLabel.TrimStart().StartsWith("sep", StringComparison.OrdinalIgnoreCase);

        return isOdd ? ("odd", OddSemesters) : ("even", EvenSemesters);
    }

    private async Task<PeriodResetStatusResponse> EvaluatePeriodResetStatusAsync(
        AcademicPeriod period, int activeAssignmentsCount, CancellationToken cancellationToken)
    {
        var report = await tutoring.SemesterReports.AsNoTracking()
            .SingleOrDefaultAsync(r => !r.IsDeleted && r.PeriodId == period.Id, cancellationToken);
        var coordinatorFinalized = report?.FinalizedAt is not null;

        var completion = await schedule.GetCompletionAsync(period.Id, null, cancellationToken);
        var completed = completion?.Completed ?? 0;
        var expected = completion?.Expected ?? 0;
        var allReportsSubmitted = expected > 0 && completed >= expected;

        var months = AcademicPeriodService.GetReportMonths(period.Id, period.Label);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var lastPeriodDate = months.Length > 0
            ? months[^1].AddMonths(1).AddDays(-1)
            : today;
        var periodConcludedOrFinalized = coordinatorFinalized || !period.IsActive || today > lastPeriodDate;

        var canReset = periodConcludedOrFinalized
            && coordinatorFinalized
            && allReportsSubmitted
            && activeAssignmentsCount > 0;

        string message;
        if (activeAssignmentsCount == 0)
            message = "No hay asignaciones de grupo activas en este periodo; los tutores autorizados ya se encuentran sin grupo asignado.";
        else if (!allReportsSubmitted)
            message = $"Faltan informes obligatorios por enviar ({completed} de {expected} completados) antes de reiniciar el periodo.";
        else if (!coordinatorFinalized)
            message = "Todos los informes están enviados, pero el coordinador aún debe finalizar el cierre del periodo en el Reporte Semestral.";
        else
            message = "Periodo finalizado y todos los informes enviados. Puedes reiniciar las asignaciones para dejar a los tutores autorizados sin grupo asignado.";

        return new(
            periodConcludedOrFinalized,
            coordinatorFinalized,
            report?.FinalizedAt,
            allReportsSubmitted,
            completed,
            expected,
            activeAssignmentsCount,
            canReset,
            message);
    }

    private Task<AcademicPeriod?> FindPeriodAsync(int periodId, CancellationToken cancellationToken) =>
        tutoring.AcademicPeriods.AsNoTracking().FirstOrDefaultAsync(p => !p.IsDeleted && p.Id == periodId, cancellationToken);

    private async Task<IReadOnlyList<TutorRosterCareerOption>> LoadCareersAsync(CancellationToken cancellationToken) =>
        await tutoring.Careers.AsNoTracking()
            .Where(c => !c.IsDeleted && c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new TutorRosterCareerOption(c.Id, c.Name))
            .ToArrayAsync(cancellationToken);

    private static AcademicCareer? MatchCareer(List<AcademicCareer> careers, string careerName)
    {
        var norm = NormalizeForMatch(careerName);
        if (string.IsNullOrEmpty(norm)) return null;
        return careers.FirstOrDefault(c =>
            NormalizeForMatch(c.Name) == norm
            || NormalizeForMatch(c.ShortName ?? "") == norm
            || NormalizeForMatch(c.Name).Contains(norm, StringComparison.Ordinal));
    }

    private static string NormalizeForMatch(string raw)
    {
        var decomposed = string.Join(' ', raw.Trim().ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
